# Research: Planos, módulos, exceções e parâmetros

Decisões técnicas da 007. Legenda como na spec: **[Lucas]**, **[Proposta]**, **[Builder]**. Nenhuma pesquisa externa foi necessária: tudo se apoia no que a 001 a 006 já usam (EF Core + Npgsql, `xmin`, outbox, conexão e transação únicas por command, `IGestaoConsulta`).

## R1. Plano como agregado da Gestao **[Proposta]**

- **Decisão:** entidade `Plano` no schema `gestao`, com `Codigo` (único por produto, imutável, `^[A-Z][A-Z0-9_]{1,49}$`), `Nome`, `Descricao`, `Produto`, `Situacao` (`Ativo | Arquivado`), módulos incluídos (tabela `PlanoModulo`, FK para `Modulo`) e limites padrão (coluna `jsonb` com o mapa `chave → inteiro`). `Versao` = `xmin` (edição com a versão lida, como a licença, research R4 da 002).
- **Regras no domínio:** módulos do mesmo produto e com o `*.CORE`; limites só do catálogo (R2) e ≥ 0; `Arquivar`/`Reativar` com `CONFLITO` se já estiver na situação; código, produto e id nunca mudam.
- **Valores padrão de parâmetro do plano** não ficam no plano: são `ParametroValor` com escopo `Plano` e `EscopoId = PlanoId` (a tabela da 001 já tem o escopo; só passa a ser aceito). A leitura do plano junta os valores para mostrar.
- **Alternativa descartada:** limites em tabela `PlanoLimite` (uma linha por chave). Com catálogo fixo de quatro chaves, o `jsonb` é mais simples e é como o contrato `configuracao.v1` já os representa.

## R2. Catálogo de limites fixo **[Lucas, Q2]**

- **Decisão:** classe estática `CatalogoLimites` no Domain com `MaxUsuarios`, `MaxUnidades`, `MaxInstancias`, `MaxMensagensMes`. Validação de plano e de sobrescrita usa a lista; chave fora → `VALIDACAO` no campo `limites.<chave>`.
- **Limite efetivo** (função pura no Domain, `Limites.Efetivos(plano, sobrescrita)`): para cada chave, a sobrescrita se houver, senão a do plano; chave ausente nos dois = sem limite (não aparece no mapa).
- **Por quê:** o Backoffice aplica duas dessas chaves; uma chave errada em produção seria um limite que ninguém aplica.

## R3. Licença com plano: expand agora, contract depois **[Proposta; Art. VIII]**

- **Decisão:** `Licenca` ganha `PlanoId` (uuid, **coluna nula no banco**, FK para `Plano`) e `LimitesSobrescritos` (`jsonb`, default `'{}'`). A coluna texto `Plano` **fica** e passa a guardar sempre o código do plano (o domínio a mantém igual a `Plano.Codigo`, que é imutável, então não diverge).
- **No domínio** o plano é obrigatório: `Licenca.Registrar(..., Plano plano, ...)` e `Editar(Plano plano, ...)` recebem a entidade e conferem produto igual (`VALIDACAO` no campo `plano`) e plano `Ativo` (`REGRA_NEGOCIO`; trocar para o mesmo plano arquivado em que a licença já está é aceito, para editar só a validade ou a sobrescrita).
- **API:** o campo `plano` do pedido continua texto, agora o **código** do plano do produto. O 400 diz "Plano X não existe no produto Y".
- **Contract (fora da 007):** tornar `PlanoId` obrigatório no banco e tirar a coluna texto, numa feature futura, depois de a 007 estar em produção (Art. VIII, dois deploys). Fica anotado no plano.
- **Por quê:** a coluna nula e a coluna antiga mantidas deixam o `Down` da migração seguro e não quebram uma versão anterior da aplicação durante o deploy.

## R4. Migração dos planos em texto livre **[Lucas, Q1]**

- **Decisão:** a migração `AdicionarPlanos` (Gestao), depois de criar as tabelas e colunas, roda SQL de dados revisado:
  1. para cada `(Produto, código derivado)` distinto das licenças, cria um `Plano` `Ativo` com `Codigo` derivado, `Nome` = o primeiro texto original (ordem alfabética), todos os módulos do produto e `Limites = '{}'`;
  2. liga cada licença ao plano (`PlanoId`) e grava o código em `Licenca.Plano`.
- **Código derivado:** `trim`, acentos trocados (`translate` com a tabela do português), maiúsculas, todo trecho fora de `[A-Z0-9]` vira `_`, `_` das pontas removidos, até 50 caracteres; vazio → `LEGADO`; começando por dígito → prefixo `P_`. Textos que dão o mesmo código no mesmo produto ("Trial" e "trial") viram **um** plano (mesmo conteúdo: todos os módulos, sem limite). **[Builder]**: a função SQL exata.
- **Ids:** `gen_random_uuid()` (Postgres 13+; o projeto usa o 18). Não precisam ser v7: o plano legado não é ordenado por id.
- **Efeito no produto:** módulos, limites e parâmetros da configuração ficam iguais; só `licenca.plano` passa do texto ao código (o ETag muda uma vez). A migração **não grava** `ConfiguracaoTenantAlterada` (SQL de migração não escreve na outbox; os produtos releem no fim do cache de 5 min e ainda não estão em produção). Ajuste de redação na SC-004 registrado no analyze.
- **Down:** tira `PlanoId`, `LimitesSobrescritos` e as tabelas novas; a coluna `Licenca.Plano` continua com o código (texto válido para a versão anterior).
- **Teste:** banco à parte, migra até `AdicionarModulosProduto`, insere empresas e licenças com planos "Trial", "trial", "Plano Básico 2" e "2025" em dois produtos, migra para a última, confere planos, `PlanoId`, módulos e limites; desce e sobe de novo (padrão do `MigracaoSessaoSuporteTests`).

## R5. Exceção de módulo (`ModuloEmpresa`) **[Proposta]**

- **Decisão:** tabela `gestao."ModuloEmpresa"` (`Id`, `EmpresaId` FK `Empresa`, `Modulo` FK `Modulo.Codigo`, `Ligado` bool, `AlteradoEm`), índice único `(EmpresaId, Modulo)`. `PUT /empresas/{id}/modulos/{modulo}` cria ou substitui; `DELETE` remove (idempotente: 204 mesmo sem exceção, e sem evento).
- **Módulos efetivos** (função pura `Modulos.Efetivos(doPlano, excecoes)`): `(plano ∪ ligados) − desligados`, ordenados por código ordinal (como hoje, research R3 da 004).
- **Recusas:** módulo inexistente → 404; empresa sem licença não cancelada do produto do módulo → 422 `REGRA_NEGOCIO`; desligar `*.CORE` → 422 `REGRA_NEGOCIO`.
- **Licença cancelada depois:** as exceções ficam guardadas e voltam a valer com a licença nova (ninguém as apaga sozinho).

## R6. Catálogo de módulos fixo **[Lucas, Q7]**

- **Decisão:** os 10 módulos do seed da 004 continuam; só `GET /api/v1/produtos/{produto}/modulos` (código, nome, ordem). Módulo novo = `HasData` + migração, junto com o código no produto.

## R7. Parâmetros dos produtos **[Proposta]**

- **Definições pela API:** `POST /api/v1/parametros` cria definição de módulo `CRM.*` ou `BOT.*` (o módulo precisa existir no catálogo); a chave começa com `crm.` ou `bot.` conforme o produto do módulo e segue o padrão do schema (`^[a-z]+(\.[A-Za-z0-9]+)+$`). `EscoposPermitidos` sempre contém `Sistema`. `SomenteStaff = true` (só o staff altera, como todo parâmetro nesta feature).
- **Edição:** `PUT /api/v1/parametros/{chave}` muda `descricao`, `valorPadrao`, `minimo`, `maximo`, `valoresPermitidos` e `escoposPermitidos`; `chave`, `tipo` e `modulo` no corpo diferentes do atual → 400. Definição `auth.*` → 422 `REGRA_NEGOCIO` (seed, FR-014).
- **Faixa e escopos com valores gravados (FR-017):** a edição confere o `valorPadrao` e todos os `ParametroValor` da definição contra a faixa nova e os escopos novos; algum fora → 409 `CONFLITO` com os escopos (`Plano <codigo>`, `Empresa <codigo>`) no `detail`. Nada muda.
- **Valores:** `PUT|DELETE /api/v1/parametros/{chave}/valores/planos/{planoId}` e `.../valores/empresas/{empresaId}` (corpo `{ "valor": <json> }`). O `DefinirValorParametroCommand` da 001 vira o caso Empresa desse endpoint, ganhando o irmão Plano. `auth.*` aceita só Empresa (escopos do seed).
- **Leitura:** `GET /api/v1/parametros?produto=&modulo=` (definições) e `GET /api/v1/empresas/{id}/parametros?produto=` (cada definição do produto com o valor resolvido e a **origem**: `Empresa`, `Plano` ou `Sistema`).
- **Resolução** (função pura `Parametros.Resolver(empresa?, plano?, padrao)`), usada pela configuração e pela leitura do staff: Empresa → Plano (da licença do produto, inclusive cancelada, para a configuração continuar coerente com a 004) → Sistema.

## R8. Limites na Identidade e trava de concorrência **[Lucas, Q4, Q5; Proposta]**

- **Leitura:** `IGestaoConsulta.LimitesAsync(empresaId)` → por produto com licença não cancelada, os limites efetivos (R2). A Identidade só lê; não conhece plano (Art. III).
- **Onde confere:** `RegrasAcesso` ganha `ConferirVagasAsync(empresaId, produtosNovos)`, chamado em:
  - `CriarAcessoHandler`: todos os produtos do acesso;
  - `EditarAcessoHandler`: só os produtos **acrescentados** (`novos − antes`), e só se o acesso está `Pendente` ou `Ativo`;
  - `MudarSituacaoAcessoHandler` na reativação: os produtos do acesso.
  Os três atendem a Minha empresa e o staff (mesmos commands), então a regra vale nas duas rotas (Q5).
- **Contagem:** a da 005 (`ContarPorProdutoAsync`: acessos `Pendente` ou `Ativo` com o produto). Recusa se `usadas + 1 > MaxUsuarios`. Baixar o limite não mexe em nada (Q4): a regra só existe na liberação.
- **Concorrência (FR-022):** antes de contar, `ITravaLimites.TravarAsync(chaves)` executa `pg_advisory_xact_lock(hashtextextended('limite:usuarios:<empresa>:<produto>', 0))` na conexão da transação do command, em ordem ordinal das chaves (sem deadlock entre pedidos com vários produtos). A trava cai no commit ou rollback. Implementação na Infrastructure sobre a `ConexaoBanco` da 001.
- **Erro:** `422 LIMITE_LICENCA_ATINGIDO` (código novo em `Error.Codigos`; já está em `docs/contratos/erros.md`), `detail` "O TARSYSBOT permite 2 usuários e a empresa já tem 2." e `errors.produtos = ["TARSYSBOT"]` (um item por produto estourado). Nada é gravado (o pipeline desfaz a transação).
- **`vagasTotal`:** `ObterEmpresaDoAtorHandler` lê `LimitesAsync` e preenche com `MaxUsuarios` (ou `null`).
- **Staff de suporte:** não há código: a sessão de suporte não cria `Acesso`. Um teste conta as vagas com uma sessão aberta (FR-024).

## R9. `MaxUnidades` **[Lucas, Q6]**

- **Decisão:** na Gestao, `IncluirUnidadeHandler` e a reativação em `MudarUnidadeHandler` leem o menor `MaxUnidades` efetivo entre as licenças não canceladas da empresa (consulta nova no repositório de empresas) e as unidades ativas do agregado `Empresa`; com trava `limite:unidades:<empresa>` (R8). `ativas + 1 > limite` → 422 `LIMITE_LICENCA_ATINGIDO` (`detail` com o limite; `errors.unidades`).
- **Criar empresa** (com as unidades iniciais) não confere: a empresa nasce sem licença.

## R10. Quem recebe `ConfiguracaoTenantAlterada` **[Proposta; FR-026]**

Regras por mudança (uma linha por empresa e produto, na transação do command, pela `AvisosProdutos` da 004):

| Mudança | Quem recebe |
|---|---|
| Plano: módulos ou limites mudaram | cada empresa com licença **não cancelada** desse plano, no produto do plano |
| Plano: só nome ou descrição; arquivar; reativar | ninguém (não aparece na configuração) |
| Licença criada | `TenantProvisionado` v2 (004), agora com os módulos efetivos |
| Licença editada (plano, validade, sobrescrita) ou mudou de status | a empresa, no produto da licença (como na 004) |
| Exceção de módulo criada, trocada ou removida | a empresa, no produto do módulo, **se** os módulos efetivos mudaram |
| Definição criada | cada empresa com licença não cancelada do produto do módulo |
| Definição editada: `valorPadrao` | as empresas do produto cujo valor resolvido vem do Sistema (sem valor próprio e sem valor no plano da licença) |
| Definição editada: `escoposPermitidos` | cada empresa com licença não cancelada do produto (a lista vai na configuração) |
| Definição editada: só descrição, faixa ou enum | ninguém |
| Valor no plano gravado ou removido | as empresas com licença não cancelada desse plano **sem** valor próprio |
| Valor na empresa gravado ou removido | a empresa, no produto do módulo (como na 004, research R12) |

- **Leituras novas** na porta `IProdutosDaEmpresa`: empresas por plano e por produto (licença não cancelada) e, para o caso do `valorPadrao`, as que não têm valor próprio nem do plano.
- **Volume:** um evento por empresa; com centenas de empresas num plano a transação grava centenas de linhas na outbox, o que o worker da 001 já entrega em lotes. Sem limite artificial.
- **`auth.*`:** nenhuma mudança avisa produto (como na 004).

## R11. Configuração e `TenantProvisionado` com o efetivo **[Proposta]**

- `ConsultaConfiguracao` (004) passa a: ler o plano da licença escolhida (a vigente, senão a cancelada mais recente), os módulos do plano e as exceções da empresa (R5), os limites do plano e a sobrescrita (R2), e os valores de parâmetro do plano e da empresa (R7). Ordem e formato iguais aos de hoje (ETag estável).
- `AvisosProdutos.ProvisionarAsync` passa a mandar os módulos efetivos (hoje todos os do produto).
- O schema `configuracao.v1` não muda; só a descrição de `limites` e de `modulos` (sem "enquanto não houver catálogo"). `TenantProvisionado.v2` idem na descrição de `modulos`.

## R12. Rotas e controllers **[Proposta]**

- `StaffPlanosController` (`/api/v1/planos*`, `/api/v1/produtos/{produto}/modulos`), `StaffParametrosController` (`/api/v1/parametros*`), exceções e parâmetros resolvidos da empresa no `StaffEmpresasController` (`/api/v1/empresas/{id}/modulos*`, `/api/v1/empresas/{id}/parametros`). Todos `[AdministrativeAccess]` (token do staff ou chave fora de produção), como 002–006.
- Licença: `StaffLicencasController` (já existe) com os campos novos; `LicencaDto` ganha `planoId`, `planoNome`, `limites` (sobrescrita) e `limitesEfetivos`.
- Contrato em [contracts/planos-parametros-api.openapi.yaml](contracts/planos-parametros-api.openapi.yaml), conferido contra o OpenAPI gerado (`OperacoesOpenApi`).

## R13. Testes **[Proposta]**

- Unitários: `Plano`, `Licenca` (plano, sobrescrita), `ModuloEmpresa`, funções puras (`Limites.Efetivos`, `Modulos.Efetivos`, `Parametros.Resolver`), `ParametroDefinicao` (edição de faixa e escopos), `CatalogoLimites`.
- Integração (pasta nova `IntegrationTests/Planos/`): cenário com staff (chave), empresa piloto com licenças de CRM e Bot, `ReceptorWebhookFalso`; um arquivo por história; concorrência com duas chamadas em paralelo (`Task.WhenAll`) sobre a última vaga; migração em banco à parte (R4); "Pronto quando".
- Regressão: os testes da 002/004 que mandam `plano` em texto livre passam a criar o plano antes (helper no cenário). É a única mudança em teste antigo; nenhuma asserção muda.

# Revisão da feature 007 — Planos, módulos e parâmetros (G5)

Registro das verificações da fase final (T037). As evidências de cada task estão sob ela no [tasks.md](tasks.md).

## Commits (branch `007-planos-modulos-parametros`)

| Fase | Commit |
|---|---|
| Spec (G1) e plano (G2) | `0dcc5c5`, `83d28b4` |
| Fase 1–2: domínio, mapeamentos, migração `AdicionarPlanos`, testes antigos no código do plano | `03fb6c9` |
| US1: catálogo de planos e módulos | `9d2ade3` |
| US2: licença com plano e configuração efetiva | `d5a5eac` |
| US3: limites de usuários e unidades | `032fe54` |
| US4: exceções de módulo por empresa | `eb6e1df` |
| US5: definições e valores de parâmetro | `8183410` |
| US6: contratos e "Pronto quando" | `813caaf` |
| Docs do front, contratos, padrões, Render e roadmap | `57f760e` |
| Revisão (este arquivo) | o commit `docs(007)` seguinte a `57f760e` |

## Checagem final (constituição §13)

- `dotnet build -warnaserror`: 0 avisos, 0 erros.
- `dotnet format --verify-no-changes`: limpo.
- `dotnet test`: 853 de 853 (unitários, arquitetura e integração).
- Migração `AdicionarPlanos` e SQL de dados revisados (abaixo). Nenhum pacote novo. Nenhum segredo no código.
- Links dos docs alterados conferidos por script: 0 quebrados.
- Quickstart: a parte automática é a suíte acima; a parte manual é na homologação, depois do deploy do Lucas ([homologacao-render.md](../../docs/processo/homologacao-render.md), "Banco (007)").

## Ordem do trabalho (Art. VI)

Teste antes do código em todas as histórias, com o vermelho registrado no tasks.md. Exceção registrada:

- **T032 ("Pronto quando"):** verde de primeira, porque as histórias já estavam prontas; vale como prova de ponta a ponta, não como guia do código.
- **Fase 8 depois do US4 e do US5:** o brief punha o US6 antes; o T029 e o T032 usam as rotas e os dados de todas as histórias (tasks.md, Dependências).

## Desvios do plano

- **Testes antigos:** três asserções da 002/004 trocaram o texto do plano pelo código (`"Piloto estendido"` → `"PILOTO_ESTENDIDO"`, `"Recente"`/`"Atual"` → `"RECENTE"`/`"ATUAL"`), porque `licenca.plano` passa a ser o código (R3).
- **Exceções de módulo no cálculo desde o US2:** `EfetivoDaEmpresa` já soma as exceções (a tabela ficou vazia até o US4), para a configuração e o provisionamento usarem uma regra só.
- **`VagasDeUsuario`:** classe própria em vez de método em `RegrasAcesso` (precisa da trava, das consultas e do registro). `IGestaoConsulta.LimitesAsync` devolve `LimitesConsulta` (a Identidade não enxerga tipos da Gestao). O log do 422 passa por `IRegistroCasoDeUso.LimiteAtingido` (a Application não tem pacote de logging).
- **`errors` no ProblemDetails:** o `Problemas` emite `errors` sempre que o erro tem campos, não só em `VALIDACAO` (é como o `LIMITE_LICENCA_ATINGIDO` diz o que não coube).
- **Trava de unidades:** o `FOR UPDATE` que o `EmpresaRepositorio.ObterAsync` já fazia (001), sem advisory lock novo; o teste de concorrência de unidades prova.
- **Filtros dos testes de contrato 002 e 004:** excluem as rotas da 007 (`/planos`, `/modulos`, `/parametros`, campos novos da licença), que têm contrato próprio.
- **Módulo inexistente:** conferido no handler (400 `VALIDACAO`), não no validator, porque precisa do banco.
- **`DefinirValorParametroCommand` da 001:** passou a conferir que a empresa existe (404); os testes da 001 criam empresas reais.
- **Rota de ação do plano:** `planos/{id}/{acao:regex(^(arquivar|reativar)$)}`; ação desconhecida dá 404 (antes 400), como o contrato declara.

## Padrões

- CQRS próprio: um command ou query por caso de uso, com validator; handlers finos chamando o domínio (`Plano`, `Licenca`, `ParametroDefinicao`), que devolve `Result`.
- Controllers finos: `StaffPlanosController`, `StaffParametrosController`, rotas novas no `StaffEmpresasController`.
- Leitura por projeção (`ConsultasParametros`, `ConsultasGestao`), `AsNoTracking`.
- Índices únicos novos traduzidos para 409 (`TraducaoUnicidade`).
- Uma migração aditiva; o `Down` desfaz o esquema (testado subindo, descendo e subindo).

## Spec

| Requisito | Teste |
|---|---|
| FR-001–FR-005 (planos) | `PlanosTests` (9), `PlanoTests` (9 unitários) |
| FR-006 (módulos só leitura) | `PlanosTests` |
| FR-007, FR-008, FR-010 (licença com plano, sobrescrita) | `LicencaComPlanoTests` (4), `LicencaPlanoTests` (6 unitários) |
| FR-009, SC-004 (migração) | `MigracaoPlanosTests` |
| FR-011, FR-012 (exceções de módulo, módulos efetivos) | `ExcecoesModuloTests` (3) |
| FR-013–FR-018 (parâmetros) | `DefinicoesParametroTests` (5), `ValoresParametroTests` (3), `ParametroDefinicaoEdicaoTests` (9 unitários), `ResolucaoTests` (6 unitários) |
| FR-019, FR-021, FR-023, FR-024 (usuários) | `LimiteUsuariosTests` (4) |
| FR-020 (unidades) | `LimiteUnidadesTests` (2) |
| FR-022 (concorrência) | `LimiteConcorrenciaTests` (2) |
| FR-025 (configuração) | `LicencaComPlanoTests`, `ContratoConfiguracaoComPlanoTests` |
| FR-026 (eventos) | testes de eventos das histórias (tabela do R10) |
| FR-027 (auditoria) | `PlanosTests`, `ExcecoesModuloTests`, `DefinicoesParametroTests`, `LicencasTests` |
| FR-029 (contratos) | `ContratoPlanosTests`, `ContratoConfiguracaoComPlanoTests`, `ValidadorSchemaTests` (exemplo novo) |
| FR-028 ("Pronto quando") | `ProntoQuandoPlanosTests` |
| SC-005 (sem regressão) | suíte inteira verde |

## Migração e SQL de dados

`20261207155408_AdicionarPlanos`: `CreateTable` (`Plano`, `PlanoModulo`, `ModuloEmpresa`), `AddColumn` (`Licenca.PlanoId` nula, `Licenca.LimitesSobrescritos` com default), índices e FKs (`Restrict`, exceto `PlanoModulo` → `Plano` em cascata). Nada é apagado. O SQL de dados no fim do `Up`:

- deriva o código do texto (trim, sem acento, maiúsculas, `_` no lugar do resto, até 50; vazio → `LEGADO`; começando por dígito ou com uma letra → `P_`);
- cria um plano `Ativo` por produto e código, com todos os módulos do produto e `{}` de limites; nome = o menor texto original;
- liga cada licença ao plano e grava o código na coluna texto;
- não grava evento na outbox (nada muda para o produto além de `licenca.plano`).

## Achados da revisão

1. **`Down` não devolve o texto original da licença (baixo):** depois do `Down`, `Licenca.Plano` fica com o código (`PLANO_BASICO_2`), não com o texto de antes ("Plano Básico 2"). A versão anterior trata a coluna como texto livre, então funciona; só o rótulo muda. Aceito: guardar o texto original exigiria coluna extra só para o rollback.
2. **Textos parecidos viram um plano só (esperado):** "Trial" e "trial", ou "Plano Básico" e "Plano Basico", geram o mesmo código e caem no mesmo plano legado (o teste da migração cobre "Trial"/"trial"). Bom para o catálogo; o staff renomeia depois se quiser.
3. **Baixar o limite do plano durante uma liberação (baixo):** editar o plano não pega a trava de vagas (`limite:usuarios:<empresa>:<produto>`), então uma liberação que já leu o limite antigo pode passar ao mesmo tempo que o limite baixa. Efeito: no máximo um acesso a mais, que o Q4 já aceita (baixar não tira ninguém). Aceito.
4. **`Licenca.Plano` texto ainda existe (pendência planejada):** o domínio grava os dois campos; nada lê a coluna texto para decidir. O contract (tirar a coluna, `PlanoId` obrigatório) fica para uma feature pequena depois da 007 em produção ([roadmap](../../docs/produto/roadmap-features.md)).
5. **Licença suspensa conta para `MaxUnidades` (conforme a spec):** o menor limite é entre as licenças **não canceladas**, então uma licença suspensa com limite menor segura as unidades. É o que o Q6 pede; fica registrado para o staff saber.

## O que depende do Lucas

- **G3** (revisão desta branch) e o merge na `main`.
- Deploy na homologação do Render e a conferência dos planos legados ([homologacao-render.md](../../docs/processo/homologacao-render.md), "Banco (007)"); depois, a parte manual do [quickstart](quickstart.md).
- Combinar com o CRM e o Bot as chaves dos parâmetros `crm.*` e `bot.*` antes de cadastrá-las.

## Aviso ao CRM e ao Bot

Sem mudança de forma no schema da configuração nem nos eventos (só descrições e um exemplo novo, [`configuracao.com-plano.json`](../../docs/contratos/exemplos/configuracao.com-plano.json)). Muda o conteúdo:

- `modulos` passa a ser a lista real da empresa (plano + exceções, sempre com o `*.CORE`): o produto deve esconder ou bloquear o que não está nela. As licenças antigas continuam com todos os módulos (planos legados).
- `limites` passa a vir preenchido quando o plano ou a licença tiver limite. O Backoffice aplica `MaxUsuarios` e `MaxUnidades`; **`MaxInstancias` e `MaxMensagensMes` são do produto**.
- `parametros` traz os `crm.*` e `bot.*` que o staff cadastrar, já resolvidos (Empresa → Plano → Sistema).
- `licenca.plano` é o código do catálogo (ex.: `BOT_INICIAL`), não texto livre.
- Mudança de plano, exceção, limite ou parâmetro dispara `ConfiguracaoTenantAlterada` só para as empresas afetadas.

Registrado em [`docs/contratos/README.md`](../../docs/contratos/README.md#pendências-nos-outros-repositórios); nada foi alterado nos outros repositórios.

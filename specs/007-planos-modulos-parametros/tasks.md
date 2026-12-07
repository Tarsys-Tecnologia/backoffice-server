# Tasks: Planos, módulos, exceções e parâmetros

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: **OBRIGATÓRIOS** (constituição Art. VI). Toda task de código vem depois de uma task de teste que precisa FALHAR antes da implementação. Registre a evidência do vermelho sob a task (`> Evidência red: <comando + saída resumida>`).

**Formato**: `- [ ] Txxx [P?] [USn?] descrição com caminho`. Caminhos: `src/Tarsys.Backoffice.{Api,Application,Domain,Infrastructure}/`, `tests/Tarsys.Backoffice.{UnitTests,IntegrationTests,ArchitectureTests}/`.

**Pré-condição**: G2 aprovado em 2026-12-07 (Lucas: "G2 aprovado e pode commitar"). Nenhum pacote novo. Uma migração (`AdicionarPlanos`, Gestao, com SQL de dados).

---

## Phase 1: Setup

- [X] T001 [P] Cenário de teste `CenarioPlanos`: cliente do staff (chave), empresa do piloto com licença `Trial` de `CRM` e `TARSYSBOT`, segunda empresa, `ReceptorWebhookFalso` filtrando `ConfiguracaoTenantAlterada` por empresa e produto; helpers para criar plano, pôr a licença num plano, criar acesso com produto (Administrador e staff) e ler a configuração com o `bot-api`/`crm-api`, em `tests/Tarsys.Backoffice.IntegrationTests/Planos/CenarioPlanos.cs` — research R13
  > Feito: `CenarioPlanos` com staff, `Identidades`, `CenarioMinhaEmpresa`, plano pela API, licença no plano, contagem de `ConfiguracaoTenantAlterada` na outbox por empresa e produto e leitura da configuração com o token de serviço. O filtro do receptor fica na contagem da outbox (como os testes da 004).
- [X] T002 [P] Helper `PlanoPadraoAsync(produto)` (plano com todos os módulos e sem limites, criado uma vez por produto e reaproveitado) e troca, nos preparos dos testes da 002/004/005/006 que registram licença, do texto livre pelo código desse plano; nenhuma asserção muda, em `tests/Tarsys.Backoffice.IntegrationTests/Infra/` e nos arquivos que chamam `POST /empresas/{id}/licencas` — plan "Mudanças na fundação", risco 2
  > Evidência red: só passa a ser necessário quando o T016 exigir plano do catálogo; registrar aqui a suíte antiga verde depois do T016.
  > Feito: `BackofficeFactory.PlanoPadraoAsync(produto, codigo)` cria o plano por SQL idempotente (todos os módulos, sem limites); 10 arquivos de teste da 002/004/005/006 trocaram o texto pelo código. **Desvio**: três asserções mudaram de texto para código (`"Piloto estendido"` → `"PILOTO_ESTENDIDO"` em `LicencasTests`, `"Recente"`/`"Atual"` → `"RECENTE"`/`"ATUAL"` em `ConfiguracaoConteudoTests`), porque `licenca.plano` passa a ser o código (R3). Suíte antiga verde depois do T016 parcial: 810 de 811 (a falha era ordenação instável do T007, corrigida).

---

## Phase 2: Foundational (bloqueia as histórias)

### Testes primeiro

- [X] T003 [P] Unitário: `CatalogoLimites` e `Limites.Efetivos` (sobrescrita vence, plano depois, ausente = sem chave; chave fora do catálogo e negativo recusados), `Modulos.Efetivos` (plano ∪ ligados − desligados, ordem ordinal), `Parametros.Resolver` (Empresa → Plano → Sistema, com a origem), `Vagas.Cabe`, em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/ResolucaoTests.cs` — data-model "Regras puras", R2, R5, R7
  > Evidência red: `dotnet build tests/Tarsys.Backoffice.UnitTests` → CS0234 (namespace `Tarsys.Backoffice.Domain.Gestao.Planos` não existe) e CS0246 (`Plano`, `OrigemParametro`). Verde: 429/429.
- [X] T004 [P] Unitário: `Plano` — `Criar` valida código (padrão), nome, produto licenciável, módulos do produto com o `*.CORE`, limites do catálogo ≥ 0; `Editar` não muda código nem produto; `Arquivar`/`Reativar` e `CONFLITO` na mesma situação, em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/PlanoTests.cs` — R1
  > Evidência red: mesma compilação do T003 (CS0234/CS0246). Verde junto.
- [X] T005 [P] Unitário: `Licenca` com plano — `Registrar` e `Editar` recebem `Plano`: produto diferente → `VALIDACAO` (`plano`), arquivado → `REGRA_NEGOCIO` (exceto manter o mesmo plano), grava `PlanoId` e o código em `Plano`, sobrescrita validada pelo catálogo; `ModuloEmpresa` recusa desligar `*.CORE`, em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/LicencaPlanoTests.cs` e `ModuloEmpresaTests.cs` — R3, R5
  > Evidência red: mesma compilação do T003 (`ModuloEmpresa` e assinatura nova de `Licenca.Registrar`). Os casos de `ModuloEmpresa` ficaram em `LicencaPlanoTests.cs` (sem arquivo `ModuloEmpresaTests.cs`). Verde junto.
- [X] T006 [P] Unitário: `ParametroValor.Criar` aceita `Plano` quando a definição permite; `ParametroDefinicao.Editar` (chave/tipo/módulo imutáveis, `Sistema` sempre nos escopos) e `ConferirValores` (valor fora da faixa ou do enum novo, ou em escopo retirado → lista dos escopos), em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/ParametroDefinicaoEdicaoTests.cs` — R7, FR-017
  > Evidência red: mesma compilação do T003. No verde, o caso `bot.envios-x` falhou e achou um bug: o ponto da regex da chave não estava escapado (`.` casava com `-`); corrigido para `\.`.
- [X] T007 Integração: migração `AdicionarPlanos` num banco à parte — migra até `20261203163317_AdicionarModulosProduto`, insere empresas e licenças com planos "Trial", "trial", "Plano Básico 2" e "2025" em `CRM` e `TARSYSBOT`, migra para a última e confere: um plano por produto e código derivado (`TRIAL`, `PLANO_BASICO_2`, `P_2025`), `Ativo`, todos os módulos do produto, `Limites = {}`, cada licença com `PlanoId` e `Plano` = código; depois desce para `AdicionarModulosProduto` (tabelas e colunas somem, `Licenca.Plano` com o código) e sobe de novo, em `tests/Tarsys.Backoffice.IntegrationTests/Planos/MigracaoPlanosTests.cs` — R4, FR-009, Art. VIII
  > O teste é escrito e roda vermelho (tabela `Plano` inexistente) **antes** de gerar a migração.
  > Evidência red: `dotnet test ... --filter-class "*MigracaoPlanosTests"` → `PendingModelChangesWarning: The model for context 'GestaoDbContext' has pending changes` (sem a migração `AdicionarPlanos`). Verde depois do T010 (sobe, confere, desce, sobe). Ajuste posterior: ordenar as licenças pelo código da empresa, não pelo `Id` v7 (não é monotônico no mesmo milissegundo).

### Implementação

- [X] T008 Domain: `CatalogoLimites`, `Limites`, `Modulos`, `Parametros.Resolver`, `Vagas` (T003 verde) em `src/Tarsys.Backoffice.Domain/Gestao/Planos/CatalogoLimites.cs` e `src/Tarsys.Backoffice.Domain/Gestao/Parametros/Resolucao.cs`
- [X] T009 Domain: `Plano` (T004 verde) em `src/Tarsys.Backoffice.Domain/Gestao/Planos/Plano.cs`; `Licenca` com `PlanoId`, `LimitesSobrescritos` e as assinaturas novas, `ModuloEmpresa` (T005 verde) em `src/Tarsys.Backoffice.Domain/Gestao/Licencas/`; `ParametroValor`/`ParametroDefinicao` (T006 verde); `Error.Codigos.LimiteLicencaAtingido` em `src/Tarsys.Backoffice.Domain/Abstractions/Error.cs`
  > `Licenca.Registrar`/`Editar` mudaram de assinatura; os handlers da 002 foram ajustados já aqui (parte do T016 adiantada: plano procurado por produto e código, `PlanoInexistente` no campo `plano`, produto não vendido recusado antes de procurar o plano).
- [X] T010 Mapeamentos EF (`Plano` com `Limites` `jsonb` e `xmin`, `PlanoModulo`, `ModuloEmpresa`, colunas novas da `Licenca` com `PlanoId` nulo); migração `AdicionarPlanos` gerada com `dotnet ef migrations add` + SQL de dados do R4 no `Up`; `Down` desfaz; SQL gerado revisado (T007 verde), em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/` — data-model, R4
  > `20261207155408_AdicionarPlanos`: gerada com `dotnet ef migrations add` (só `CreateTable`, `AddColumn`, índices e FKs; `Down` desfaz) + SQL de dados do R4 no fim do `Up` (tabela temporária com o código derivado; uma letra só também ganha `P_` para caber no padrão do código; `Nome` = menor texto original em collation C).
- [X] T011 Portas: `IPlanoRepositorio`, `IExcecaoModuloRepositorio`, extensões de `IParametroRepositorio` (valor por escopo, valores da definição), `IGestaoConsulta.LimitesAsync`, `IProdutosDaEmpresa` (empresas por plano, por produto, sem valor próprio), `ITravaLimites`; implementações na Infrastructure (`TravaLimites` com `pg_advisory_xact_lock` na conexão da transação), em `src/Tarsys.Backoffice.Application/` e `src/Tarsys.Backoffice.Infrastructure/` — R8, R10
  > Em andamento por história: cada porta entra com o primeiro handler que a usa (`IPlanoRepositorio` no US1, `ITravaLimites` e `LimitesAsync` no US3, `IExcecaoModuloRepositorio` no US4, extensões de `IParametroRepositorio` no US5). Marcada quando a última entrar.
  > Parcial no US3: `ITravaLimites` + `TravaLimites` (`pg_advisory_xact_lock(hashtextextended(chave, 0))` em ordem ordinal na conexão da transação) e `IGestaoConsulta.LimitesAsync`.
  > Completo: `IExcecaoModuloRepositorio` entrou no US4 (no arquivo da feature, com a implementação `ExcecaoModuloRepositorio`) e as extensões de `IParametroRepositorio` e de `IProdutosDaEmpresa` no US5.

**Checkpoint**: build sem aviso, migração aplicada no Testcontainers, suíte antiga verde (com o T002 aplicado quando o T016 entrar).

---

## Phase 3: US1 — Catálogo de planos (P1) 🎯 MVP

### Testes primeiro

- [X] T012 [P] [US1] Integração: criar plano (201, `Location`), listar por produto e situação (com `licencas`), detalhe (módulos, limites, valores de parâmetro do plano, `versao`), 409 código repetido no produto (mesmo código em outro produto passa), 400 para módulo de outro produto, sem `*.CORE`, limite fora do catálogo e negativo; editar com `versao` (409 com versão velha); arquivar/reativar (409 na mesma situação); módulos do produto (`GET /produtos/{produto}/modulos`); 403 com token que não é do staff; auditoria gravada, em `tests/Tarsys.Backoffice.IntegrationTests/Planos/PlanosTests.cs` — FR-001–FR-006, FR-027
  > Evidência red: `dotnet test ... --filter-class "*Planos.PlanosTests"` → 12 de 12 falhando com `404 NotFound` (sem rotas). Verde: 12/12. Os limites vão como objeto com chaves em PascalCase (contrato); objeto anônimo do C# sai em camelCase e é recusado (VALIDACAO `limites.maxUsuarios`). Commit `9d2ade3`.

### Implementação

- [X] T013 [US1] `CriarPlanoCommand`, `EditarPlanoCommand`, `MudarSituacaoPlanoCommand` com validators; `ListarPlanosQuery`, `ObterPlanoQuery`, `ListarModulosQuery` por projeção `AsNoTracking`, em `src/Tarsys.Backoffice.Application/Gestao/Features/Planos/` — R1, R6
  > `Gestao/Features/Planos/Planos.cs` (commands, queries, validators) e porta `IPlanoRepositorio` em `Gestao/Planos/Portas.cs`; `PlanoRepositorio` e `ConsultasPlanos` em `Infrastructure/Persistence/Gestao/Planos.cs`; índice `IX_Plano_Produto_Codigo` traduzido para `CONFLITO`. O `EditarPlanoHandler` ainda não grava eventos (entra no T017).
- [X] T014 [US1] `StaffPlanosController` (`/api/v1/planos*`, `/api/v1/produtos/{produto}/modulos`) com `[AdministrativeAccess]` (T012 verde) em `src/Tarsys.Backoffice.Api/Controllers/Gestao/StaffPlanosController.cs`

---

## Phase 4: US2 + US6 (parte) — Licença com plano e configuração efetiva (P1)

### Testes primeiro

- [X] T015 [P] [US2] Integração: registrar e editar licença com `plano` = código do catálogo; 400 plano inexistente ou de outro produto; 422 plano arquivado (manter o mesmo arquivado passa); sobrescrita `limites` (aceita, remove, 400 fora do catálogo); leitura da licença em `GET /empresas/{id}` com `planoId`, `planoNome`, `limites`, `limitesEfetivos`; configuração do produto com `licenca.plano` = código, `modulos` do plano, `limites` efetivos (plano + sobrescrita) e válida no schema `configuracao.v1`; `TenantProvisionado` v2 com os módulos do plano; editar o plano (módulos ou limites) → `ConfiguracaoTenantAlterada` para as empresas com licença não cancelada no plano e nenhuma para a empresa com licença cancelada nele nem para empresa de outro plano; renomear o plano → nenhum evento, em `tests/Tarsys.Backoffice.IntegrationTests/Planos/LicencaComPlanoTests.cs` — FR-003, FR-007, FR-008, FR-010, FR-025, FR-026, R10, R11
  > Evidência red: `dotnet test ... --filter-class "*LicencaComPlanoTests"` → 3 de 4 falhando (`KeyNotFoundException` em `planoId` na leitura da licença; `EventosAsync` esperado 1, achado 0 ao editar o plano). O caso de plano inexistente/arquivado já passava pela parte do T016 adiantada na fundação. Verde: 4/4. Suíte inteira depois do US2: 826/827; a falha era o filtro do `ContratoProdutosTests` (004), que pegava `GET /api/v1/produtos/{produto}/modulos` por conter `/produtos/`; o filtro passou a excluir as rotas que começam com `/api/v1/produtos/` (são da 007, conferidas no T029).

### Implementação

- [X] T016 [US2] `RegistrarLicencaCommand`/`EditarLicencaCommand` com plano do catálogo e `limites`; `LicencaDto` com os campos novos; `StaffLicencasController` com os campos novos (aplicar o T002 junto) — R3
  > `LicencaDto` ganhou `PlanoId`, `PlanoNome`, `Limites` (sobrescrita) e `LimitesEfetivos` (projeção com `left join` no plano).
- [X] T017 [US2] `ConsultaConfiguracao` com plano, módulos efetivos (sem exceções ainda: lista vazia) e limites efetivos; `AvisosProdutos.ProvisionarAsync` com os módulos efetivos; `EditarPlanoHandler` grava os eventos do R10 (T015 verde) — R10, R11
  > `EfetivoDaEmpresa` (Infrastructure) calcula módulos e limites efetivos para a configuração e para o `TenantProvisionado` (porta `IProdutosDaEmpresa.ModulosEfetivosAsync`). **Desvio**: as exceções de módulo já entram no cálculo aqui (a tabela fica vazia até o US4), para a configuração e o provisionamento usarem uma só regra; o T023 prova o efeito. `EditarPlanoHandler` grava os eventos do R10 por `AvisosProdutos.PlanoAlteradoAsync` (porta `EmpresasDoPlanoAsync`).

---

## Phase 5: US3 — Limites de usuários e unidades (P1)

### Testes primeiro

- [X] T018 [P] [US3] Integração: `MaxUsuarios = 2` e dois acessos (`Pendente` e `Ativo`) com o Bot → 422 `LIMITE_LICENCA_ATINGIDO` (`errors.produtos = ["TARSYSBOT"]`, nada gravado) ao: Administrador criar acesso com o Bot; Gerente criar colaborador com o Bot; staff criar acesso com o Bot; acrescentar o Bot num acesso existente; reativar um acesso desativado com o Bot. Passa: editar um acesso que já tinha o Bot; criar acesso só com o CRM; depois de desativar um acesso com o Bot. Criar acesso com CRM e Bot com só o Bot estourado → 422 e nada gravado. Baixar o limite de 5 para 2 com 4 acessos → aceito, ninguém perde o produto, próxima liberação 422. Sem `MaxUsuarios` → passa e `vagasTotal = null`; com limite, `GET /api/v1/empresa` → `vagasTotal = 2`. Sessão de suporte aberta não muda `vagasUsadas`, em `tests/Tarsys.Backoffice.IntegrationTests/Planos/LimiteUsuariosTests.cs` — FR-019, FR-021, FR-023, FR-024, Q4, Q5
  > Evidência red (código do US3 fora, testes dentro): `dotnet test ... --filter-class "*Planos.Limite*"` → 8 de 8 falhando; aqui, 201/204 onde se esperava 422 e `vagasTotal` nulo com limite. Verde: 4/4.
- [X] T019 [P] [US3] Integração: `MaxUnidades = 3` com três ativas → 422 ao criar e ao reativar unidade (`errors.unidades`); licenças em CRM (`MaxUnidades = 5`) e Bot (`3`) → vale 3; licença cancelada não conta; sem limite → passa, em `tests/Tarsys.Backoffice.IntegrationTests/Planos/LimiteUnidadesTests.cs` — FR-020, Q6
  > Red: 2 de 2 falhando (201 onde se esperava 422). Verde: 2/2.
- [X] T020 [P] [US3] Integração (concorrência): última vaga do Bot pedida por duas criações de acesso em paralelo (`Task.WhenAll`) → exatamente um 201 e um 422, e a contagem fica no limite; idem para a última unidade, em `tests/Tarsys.Backoffice.IntegrationTests/Planos/LimiteConcorrenciaTests.cs` — FR-022, R8
  > Red: 2 de 2 falhando (3 criações 201 em paralelo, esperado 1). O teste dispara três pedidos em paralelo, não dois, para a corrida ficar mais provável. Verde: 2/2.

### Implementação

- [X] T021 [US3] `RegrasAcesso.ConferirVagasAsync` (trava por empresa e produto em ordem ordinal, `LimitesAsync`, contagem da 005) chamado em `CriarAcessoHandler`, `EditarAcessoHandler` (produtos acrescentados) e `MudarSituacaoAcessoHandler` (reativar); `ObterEmpresaDoAtorHandler` com `vagasTotal`; log estruturado do 422, em `src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/` (T018 e a parte de acessos do T020 verdes) — R8
  > `VagasDeUsuario.ConferirAsync` (classe própria em vez de método em `RegrasAcesso`, porque precisa da trava, das consultas e do registro) chamado nos três handlers. **Desvios**: `IGestaoConsulta.LimitesAsync` devolve `LimitesConsulta(MaxUsuarios, MaxUnidades)` por produto (a Identidade não enxerga tipos da Gestao); o log do 422 passa pela porta `IRegistroCasoDeUso.LimiteAtingido`, porque a Application não referencia `Microsoft.Extensions.Logging` (teste de arquitetura). `ProblemDetails` passa a trazer `errors` em todo erro com campos, não só em VALIDACAO. Testes unitários de acessos montam `VagasDeUsuario` com substitutos.
- [X] T022 [US3] `IncluirUnidadeHandler` e reativação em `MudarUnidadeHandler` com trava por empresa e o menor `MaxUnidades` (T019 e a parte de unidades do T020 verdes), em `src/Tarsys.Backoffice.Application/Gestao/Features/Empresas/Unidades/Unidades.cs` — R9
  > `Unidades.ConferirVagaAsync` no `IncluirUnidadeHandler` e na reativação (só se a unidade está desativada). **Desvio**: a trava por empresa é o `FOR UPDATE` que o `EmpresaRepositorio.ObterAsync` já faz (001), sem advisory lock novo; o T020 de unidades prova. Suíte inteira: 835/835; `dotnet format` corrigiu a projeção do `ConsultasGestao` (US2), que passou sem formatar no commit anterior.

---

## Phase 6: US4 — Exceção de módulo (P2)

### Testes primeiro

- [X] T023 [P] [US4] Integração: ligar `BOT.CAMPANHAS` fora do plano → aparece na configuração só do piloto (outra empresa no mesmo plano não) e evento para o piloto/Bot; desligar módulo do plano → some; trocar ligado ↔ desligado substitui; remover → volta ao plano e evento; remover sem exceção → 204 sem evento; ligar um módulo que o plano já tem → 204 sem evento (efetivo não mudou); 422 desligar `BOT.CORE`; 422 empresa sem licença do produto; 404 módulo ou empresa inexistente; `GET /empresas/{id}/modulos?produto=` com `ligado` e `origem`, auditoria da exceção (FR-027), em `tests/Tarsys.Backoffice.IntegrationTests/Planos/ExcecoesModuloTests.cs` — FR-011, FR-012, R5, R10
  > Evidência red: `dotnet test ... --filter-class "*ExcecoesModuloTests"` → 3 de 3 falhando (404 nas rotas novas). Verde: 3/3. Suíte inteira: 837/838; a falha era o `ContratoStaffTests` (002), que pegava `/api/v1/empresas/{id}/modulos*` por começar com `/api/v1/empresas`; o filtro passou a excluir as rotas com `/modulos` e `/parametros` (são da 007, conferidas no T029). Depois: 838/838.

### Implementação

- [X] T024 [US4] `DefinirExcecaoModuloCommand`, `RemoverExcecaoModuloCommand` (auditados pelo interceptor da 001) (evento só se o efetivo mudou), `ListarModulosEmpresaQuery`; rotas no `StaffEmpresasController`; `ConsultaConfiguracao` com as exceções (T023 verde), em `src/Tarsys.Backoffice.Application/Gestao/Features/Modulos/ExcecoesModulo.cs` — R5, R11
  > `ExcecoesModulo.cs` com a porta `IExcecaoModuloRepositorio` (no próprio arquivo da feature), os dois commands, a query e o `ExcecaoModuloRepositorio` na Infrastructure; rotas no `StaffEmpresasController`. Evento só quando a situação efetiva do módulo muda (antes = exceção atual, senão o plano; depois = o pedido, ou o plano ao remover). Sem licença não cancelada: PUT e GET 422; DELETE remove sem avisar. Índice único `(EmpresaId, Modulo)` traduzido para CONFLITO. A `ConsultaConfiguracao` já lia as exceções desde o T017 (sem mudança aqui).

---

## Phase 7: US5 — Parâmetros dos produtos (P2)

### Testes primeiro

- [X] T025 [P] [US5] Integração (definições): criar `bot.envios.bloqueioPercentual` (int, 100, 50–200, Sistema/Plano/Empresa) → 201 e evento para cada empresa com licença do Bot (nenhum para empresa só com CRM); 409 chave repetida; 400 chave sem o prefixo do produto do módulo, módulo inexistente, escopos sem `Sistema`, padrão do tipo errado; 422 padrão fora da faixa; 422 módulo `BACKOFFICE.*`; editar descrição/faixa → sem evento; editar `valorPadrao` → evento só para empresas sem valor próprio e sem valor no plano; editar escopos → evento para todas do produto; 400 mudar tipo ou módulo; 409 faixa nova deixando um valor de plano fora (detail com o plano); 422 editar `auth.*`; listar por produto e módulo; detalhe com os valores; auditoria de definição e valor (FR-027), em `tests/Tarsys.Backoffice.IntegrationTests/Planos/DefinicoesParametroTests.cs` — FR-013, FR-014, FR-017, R7, R10
  > Evidência red: `dotnet test ... --filter-class "*DefinicoesParametroTests" --filter-class "*ValoresParametroTests"` → 8 de 8 falhando (404 nas rotas novas). Verde: 5/5. Apoio comum em `CenarioParametros.cs` (chave única por teste, porque as definições são globais no banco compartilhado).
- [X] T026 [P] [US5] Integração (valores e resolução): valor 120 no plano → configuração do piloto 120 (origem Plano em `GET /empresas/{id}/parametros`) e evento só para empresas do plano sem valor próprio; 150 na empresa → 150 (origem Empresa); remover o da empresa → 120; remover o do plano → 100 (Sistema); 422 escopo não permitido; 422 plano de outro produto; 400 tipo errado; 422 fora da faixa; `auth.*` com valor na empresa (passa, sem evento) e no plano (422); isolamento: valor da empresa A não aparece na B do mesmo plano; `escoposPermitidos` no contrato com `Tenant` no lugar de `Empresa`, em `tests/Tarsys.Backoffice.IntegrationTests/Planos/ValoresParametroTests.cs` — FR-015, FR-016, FR-018, R7, R10
  > Red: 3 de 3 (dentro dos 8 acima). Verde: 3/3. Suíte inteira: 843/846; as 3 falhas eram testes da 001 (`ParametrosTests`) que gravavam valor numa empresa inventada (`Guid.NewGuid()`): a gravação agora confere a empresa (404), e os testes passaram a criar a empresa. Depois: 846/846.

### Implementação

- [X] T027 [US5] `CriarDefinicaoParametroCommand`, `EditarDefinicaoParametroCommand` (com `ConferirValores`), `DefinirValorParametroCommand` por escopo (o da 001 vira o caso Empresa) e `RemoverValorParametroCommand`; `ListarDefinicoesQuery`, `ObterDefinicaoQuery`, `ParametrosDaEmpresaQuery`; `StaffParametrosController` e a rota de parâmetros no `StaffEmpresasController`; eventos do R10, em `src/Tarsys.Backoffice.Application/Gestao/Features/Parametros/` e `src/Tarsys.Backoffice.Api/Controllers/Gestao/` — R7, R10
  > `Features/Parametros/Parametros.cs` (commands, queries, validators, porta `IConsultasParametros`), `StaffParametrosController` e `GET /empresas/{id}/parametros` no `StaffEmpresasController`. O `DefinirValorParametroCommand` da 001 é o caso Empresa e passou a conferir a empresa (404). `RemoverValorParametroCommand` serve plano e empresa. Eventos do R10 por `AvisosProdutos.DefinicaoAlteradaAsync` e `ValorDoPlanoAlteradoAsync` (portas novas em `IProdutosDaEmpresa`: empresas do produto, do plano sem valor próprio e no padrão). Índices únicos da chave e do valor por escopo traduzidos para CONFLITO. **Desvio**: módulo de produto inexistente é conferido no handler (400 `modulo`) antes do domínio; módulo fora dos produtos fica com o 422 do domínio.
- [X] T028 [US5] `ConsultaConfiguracao` com o nível Plano na resolução (T025 e T026 verdes) — R11
  > `EfetivoDaEmpresa.ParametrosAsync` resolve Empresa → Plano da licença escolhida → Sistema; a `ConsultaConfiguracao` e a leitura do staff usam a mesma função (mesma licença: a vigente, senão a cancelada mais recente).

---

## Phase 8: US6 — Contratos e "Pronto quando" (P1)

- [X] T029 [P] [US6] Contrato: rotas e métodos de `contracts/planos-parametros-api.openapi.yaml` iguais aos do OpenAPI gerado (filtro `/api/v1/planos`, `/api/v1/parametros`, `/api/v1/produtos/{produto}/modulos`, `/api/v1/empresas/{id}/modulos*`, `/api/v1/empresas/{id}/parametros`), em `tests/Tarsys.Backoffice.IntegrationTests/Contratos/ContratoPlanosTests.cs` — FR-029
  > Evidência red: `KeyNotFoundException` no `OperacoesOpenApi`: a rota `planos/{id}/{acao}` do US1 não tinha a restrição de regex, então o OpenAPI gerado não trazia o enum de `acao` que o contrato declara. **Desvio**: a rota ganhou `{acao:regex(^(arquivar|reativar)$)}` (como os acessos da 003); ação desconhecida passa de 400 para 404 (o contrato só lista 204/404/409) e o `PlanosTests` foi ajustado. Verde: 19 operações iguais. Os filtros dos contratos 002 e 004 já excluíam as rotas da 007 (US2 e US4). **Ordem**: a fase 8 foi feita depois do US4 e do US5 (o brief punha US6 antes), porque o T029 e o T032 usam as rotas e os dados de todas as histórias (tasks.md, Dependências).
- [X] T030 [P] [US6] Contrato: configuração com plano, sobrescrita, exceção e parâmetros do plano e da empresa passa no `configuracao.v1`; `TenantProvisionado` v2 com módulos de plano passa no schema; exemplo novo `docs/contratos/exemplos/configuracao.com-plano.json` passa no schema, em `tests/Tarsys.Backoffice.IntegrationTests/Contratos/` — FR-025, Art. VII
  > `ContratoConfiguracaoComPlanoTests`: configuração com plano, sobrescrita, exceção e parâmetros do plano e da empresa passa no `configuracao.v1`; `TenantProvisionado` v2 com os módulos do plano passa no schema. O exemplo novo entrou no `ValidadorSchemaTests` (red: `FileNotFoundException` nas 3 teorias do exemplo; verde depois do T031).
- [X] T031 [US6] Descrições de `limites` e `modulos` em `docs/contratos/configuracao.v1.schema.json` e de `modulos` em `docs/contratos/eventos/TenantProvisionado.v2.schema.json`; exemplo novo (T030 verde)
  > Descrições de `modulos`, `limites` e `parametros[].valor` em `configuracao.v1.schema.json` e de `modulos` em `TenantProvisionado.v2.schema.json`; exemplo `docs/contratos/exemplos/configuracao.com-plano.json`. Só descrições: nenhuma mudança de forma (sem versão nova).
- [X] T032 [P] [US6] "Pronto quando" (FR-028): o roteiro do quickstart de ponta a ponta — plano `BOT_INICIAL`, licença do piloto nele, exceção `BOT.CAMPANHAS`, definição com 120 no plano; receptor com `ConfiguracaoTenantAlterada`; `bot-api` lê módulos `BOT.AUTOMACOES`, `BOT.CAMPANHAS`, `BOT.CORE`, `limites = { MaxInstancias: 1, MaxUsuarios: 2 }` e o parâmetro em 120; dois acessos com o Bot, o terceiro → 422 pelo Administrador; `vagasTotal = 2`, em `tests/Tarsys.Backoffice.IntegrationTests/Planos/ProntoQuandoPlanosTests.cs`
  > `ProntoQuandoPlanosTests` verde de primeira (as histórias já estavam prontas; serve de prova de ponta a ponta): o receptor do Bot recebe `ConfiguracaoTenantAlterada` assinada, o `bot-api` lê `BOT.AUTOMACOES`, `BOT.CAMPANHAS`, `BOT.CORE`, `{ MaxInstancias: 1, MaxUsuarios: 2 }` e o parâmetro em 120, o terceiro acesso com o Bot recebe 422 do Administrador e `vagasTotal = 2`. Códigos e chave com sufixo único (banco compartilhado). Suíte inteira: 853/853.

---

## Phase 9: Docs e polimento

- [X] T033 [P] `docs/front/16-staff-planos-e-modulos.md` (novo): planos (lista, criar, editar com `versao`, arquivar/reativar, aviso "muda a configuração de N empresas"), módulos do produto, exceções na empresa (efetivos com origem, ligar/desligar/remover, `*.CORE` travado); diagrama, estados e todos os erros — spec "Fluxos para o front", SC-006
  > Escrito: planos (lista com filtros, criar, editar com `versao` e o aviso de N empresas, arquivar e reativar), módulos do produto, exceções na empresa (origem, ligar, desligar, remover, `*.CORE` travado), diagramas, estados e todos os erros das rotas da US1 e da US4.
- [X] T034 [P] `docs/front/17-staff-parametros.md` (novo): definições (criar, editar, imutáveis, 409 da faixa), valores no plano e na empresa, valor resolvido com a origem; tipos de valor no JSON; diagrama, estados e erros — SC-006
  > Escrito: definições (criar, editar, campos imutáveis, 409 da faixa), valores no plano e na empresa, valor resolvido com a origem, tipos de valor no JSON, diagramas, estados e erros da US5.
- [X] T035 [P] `docs/front/00` (`LIMITE_LICENCA_ATINGIDO` com exemplo de ProblemDetails e `errors`), `09` (`vagasTotal`, 422 nas três liberações, desabilitar o produto sem vaga), `10` (atalhos), `11` (422 de unidade), `12` (plano do catálogo, sobrescrita, limites efetivos), `13` (422 do staff) e `README` (16 e 17)
  > `00` (`errors` no 422 e exemplo de `LIMITE_LICENCA_ATINGIDO`), `09` (`vagasTotal`, 422 nas três liberações), `10` (campos novos da licença e atalhos), `11` (`MaxUnidades`), `12` (plano do catálogo, sobrescrita, limites efetivos, 400 e 422 novos, planos legados), `13` (422 do staff) e `README` (linhas 09–13, 16 e 17).
- [X] T036 [P] `docs/contratos/erros.md` (formato do `errors` do 422) e `README`; visão §8.3 (módulos só leitura, Q7) e §8.1 com as marcas `[Lucas, 07/12]`; `docs/padroes/README.md` (seção 007: trava de limite, expand/contract da licença); `docs/processo/homologacao-render.md` (a migração cria planos legados; conferir depois do deploy); roadmap (007 com o que ficou para o contract)
  > `erros.md` (seção do `LIMITE_LICENCA_ATINGIDO` com `errors.produtos`/`errors.unidades` e exemplo), `contratos/README.md` (configuração com módulos, limites e parâmetros efetivos; pendências da 007 no CRM e no Bot), visão §8.1, §8.3 (módulos e produtos só leitura) e §8.4 com `[Lucas, 07/12]`, `padroes/README.md` (seção 007: trava, efetivo num ponto só, `errors` com campos, expand/contract, eventos, índices únicos), `homologacao-render.md` (migração e conferência dos planos legados) e roadmap (007 feita; contract da licença para depois). Links conferidos por script: 0 quebrados.
- [X] T037 Checklist final (constituição §13): `dotnet build -warnaserror`, `dotnet format --verify-no-changes`, `dotnet test` (suíte inteira, SC-005), migração e SQL de dados revisados, links dos docs conferidos; quickstart seguido; `revisao.md` com os desvios do plano, os achados e o aviso ao CRM e ao Bot
  > `dotnet build -warnaserror` 0 avisos; `dotnet format --verify-no-changes` limpo; `dotnet test` 853/853 (unitários, arquitetura e integração). Migração e SQL de dados revisados; links conferidos (0 quebrados); quickstart automático = suíte, manual fica para a homologação do Lucas. [revisao.md](revisao.md) com desvios, 5 achados (nenhum bloqueante) e o aviso ao CRM e ao Bot.

---

## Dependências e ordem

- Setup (T001–T002) e Foundational (T003–T011) antes de tudo; o T002 é aplicado junto com o T016 (quando o plano passa a ser obrigatório).
- US1 (T012–T014) antes de US2 (T015–T017): a licença precisa do catálogo.
- US3 (T018–T022) depende de US2 (limites efetivos na licença).
- US4 (T023–T024) e US5 (T025–T028) dependem de US2; independentes entre si (arquivos diferentes, exceto `ConsultaConfiguracao`: T024 e T028 em sequência).
- Phase 8 depois das histórias (o "Pronto quando" usa todas); Phase 9 por último (T033–T036 em paralelo, T037 fecha).

## Paralelo

- T001 e T002 juntas; T003–T006 juntas; T007 sozinha (banco à parte).
- Testes de cada fase marcados [P] juntos (arquivos diferentes).
- T033–T036 juntas.

## Estratégia

MVP = Foundational + US1 + US2 (o plano chega ao produto pela configuração) + US3 (o limite que a Tarsys precisa para vender). Depois US4 e US5 (P2). O "Pronto quando" (T032) fecha a feature.

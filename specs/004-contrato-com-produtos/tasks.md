# Tasks: Contrato com os produtos

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: **OBRIGATÓRIOS** (constituição Art. VI). Toda task de código é precedida por uma task de teste que deve FALHAR antes da implementação. Registre a evidência do vermelho sob a task (`> Evidência red: <comando + saída resumida>`).

**Formato**: `- [ ] Txxx [P?] [USn?] descrição com caminho`. Caminhos: `src/Tarsys.Backoffice.{Api,Application,Domain,Infrastructure}/`, `tests/Tarsys.Backoffice.{UnitTests,IntegrationTests,ArchitectureTests}/`.

**Pré-condição**: G2 aprovado em 2026-12-03 (Lucas: "G2 aprovado"). Nenhum pacote novo. Ajustes do analyze já aplicados (reprovisionar só com licença `Trial`/`Ativa`, empresa TARSYS não desativa, medição do SC-002 na T043).

---

## Phase 1: Setup

- [X] T001 [P] Validador mínimo de JSON Schema para os testes (palavras da research R11, `$ref` local) em `tests/Tarsys.Backoffice.IntegrationTests/Infra/ValidadorSchema.cs`, com teste próprio em `tests/Tarsys.Backoffice.IntegrationTests/Contratos/ValidadorSchemaTests.cs`: os exemplos de `docs/contratos/exemplos/` e `docs/contratos/eventos/exemplos/` passam; cada exemplo com um campo obrigatório removido, um `enum` errado e um campo a mais falha; nenhum schema usa palavra fora da lista
  > Evidência red: `dotnet build` dos testes de integração → CS0103 "ValidadorSchema" não existe. Verde: 18/18 (4 exemplos válidos; sem `tenantId`, com campo a mais, enum, pattern, tipo, `minItems`, `uniqueItems`, `minimum` e `propertyNames` recusados; nenhum schema usa palavra fora da lista). Números lidos pelo texto JSON (um `JsonValue` criado de `int` não converte para `decimal`).
- [X] T002 [P] `BackofficeFactory` com dois destinos de webhook (`CRM`, `TARSYSBOT`) apontando para o `ReceptorWebhookFalso`, que passa a separar o que recebeu por destino e a verificar a assinatura, em `tests/Tarsys.Backoffice.IntegrationTests/Infra/` — research R1, R13
  > Evidência red: `dotnet build` → CS0117 `BackofficeFactory` sem `HostCrm`, `HostBot`, `SegredoCrmTeste`, `SegredoBotTeste`. Verde: `ReceptorProdutosTests` 2/2 (evento para `CRM` chega em `crm.receptor.local` assinado com o segredo do CRM e não valida com o do Bot; idem `TARSYSBOT`). O receptor ganhou `EsperarAsync` e `WebhookRecebido.AssinaturaValida`.
- [X] T003 [P] Descrição de `limites` em `docs/contratos/configuracao.v1.schema.json` ("chave ausente = sem limite"; objeto vazio = nenhum limite) e o mesmo em `docs/contratos/README.md` — spec FR-006 (só descrição, Art. VII)
  > Só descrição (Art. VII): `limites` em `configuracao.v1.schema.json` e a regra de `modulos`/`limites` no `docs/contratos/README.md`.

> **Fim da fase 1:** build sem aviso, `dotnet format` limpo, suíte 507/507. No caminho, o teste de tempo do login da 003 (`TempoRespostaTests.Recusas_MesmaRespostaETempoIndistinguivel`) falhou duas vezes com a suíte inteira (diferença de 17 ms para um limite de 14,6 ms) e passou sozinho: os casos eram medidos em sequência e a carga da máquina mudava entre eles. Passou a intercalar os casos (um de cada por rodada), sem mudar os limites.

---

## Phase 2: Foundational (bloqueia as histórias)

### Testes primeiro

- [X] T004 [P] Unitário: `Empresa.Desativar`/`Reativar` (transições do data-model, `REGRA_NEGOCIO` na situação pedida), `IncluirUnidade` recusada com a empresa desativada, em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/EmpresaSituacaoTests.cs` — spec FR-014, FR-015
  > `EmpresaSituacaoTests` (5): vermelho por falta de `Desativar`/`Reativar`, verde depois da T010.
- [X] T005 [P] Integração: catálogo `gestao.Modulo` tem os 10 módulos da research R5, cada um no seu produto, em `tests/Tarsys.Backoffice.IntegrationTests/Gestao/ModulosTests.cs`
  > `ModulosTests`: vermelho (sem `Modulo` no modelo), verde depois da T011 com os 10 códigos na ordem.
- [X] T006 [P] Integração: `IAuditoria.Registrar` grava `RegistroAuditoria` na transação do command (some se o command falhar) em `tests/Tarsys.Backoffice.IntegrationTests/Pipeline/AuditoriaExplicitaTests.cs` — research R10
  > `AuditoriaExplicitaTests` (2): grava com Confirmar e some com Desfazer; vermelho sem `IAuditoria`, verde depois da T012.
- [X] T007 [P] Unitário: `AvisosProdutos` — `ConfiguracaoAlteradaAsync` grava um evento por produto com licença não cancelada (ou só o produto dado), nada sem licença; `ProvisionarAsync` monta o payload v2 (empresa, licença, módulos do produto, unidades) em `tests/Tarsys.Backoffice.UnitTests/Application/Gestao/AvisosProdutosTests.cs` — research R2, data-model "Regras de quem recebe"
  > `AvisosProdutosTests` (4): vermelho sem `AvisosProdutos`, verde depois da T013.
- [X] T008 [P] Unitário: mapa `MotivoRevogacao → motivo do evento` (`AcessoDesativado → Desativado`, `AcessoAlterado → Alterado`, `SenhaProvisoria|SenhaTrocada|SenhaRedefinida → SenhaAlterada`) e `revogadoEm` truncado para baixo em `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/MotivoRevogacaoTests.cs` — research R6, R7
  > `MotivoRevogacaoTests` (10 casos): vermelho sem `RevogacaoProdutos`, verde depois da T014.
- [X] T009 [P] Arquitetura: Gestao só usa da Identidade a `ISessoesDaEmpresa` (e Identidade continua só com a `IGestaoConsulta`); todo controller tem `[AdministrativeAccess]`, a política `ServicoConfiguracao` ou está na lista pública, em `tests/Tarsys.Backoffice.ArchitectureTests/FronteiraModulosTests.cs` e `AcessoAdministrativoTests.cs` — research R4, R8
  > `FronteiraModulosTests` + `AcessoAdministrativoTests.TodoController_TemAcessoDefinido`: vermelho sem `ServicoConfiguracao.Politica`; verde com a constante em `Api/Seguranca/ServicoConfiguracao.cs` (a política entra na US1).

### Implementação

- [X] T010 `Empresa.Desativar`/`Reativar` e a guarda em `IncluirUnidade` em `src/Tarsys.Backoffice.Domain/Gestao/Empresas/Empresa.cs` (T004 verde)
  > `Desativar`/`Reativar` devolvem `Error?` (`REGRA_NEGOCIO` na situação pedida); `IncluirUnidade` recusa com a empresa desativada.
- [X] T011 Entidade `Modulo` em `src/Tarsys.Backoffice.Domain/Gestao/Licencas/Modulo.cs`, configuração e seed em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/Configurations/`, migração `AdicionarModulosProduto` (revisada, só aditiva) e SQL idempotente em `specs/004-contrato-com-produtos/sql/gestao.sql` testado sobre 003 → 004 → 004 (T005 verde) — Art. VIII
  > Migração `20261203163317_AdicionarModulosProduto` só cria `gestao.Modulo` (check, FK para `ProdutoTarsys`, índice único Produto+Ordem) e o seed. `sql/gestao.sql` aplicado num Postgres 18 descartável depois da Gestao da 003, duas vezes, sem erro (10 módulos, histórico atualizado).
- [X] T012 Porta `IAuditoria` em `src/Tarsys.Backoffice.Application/Abstractions/Cqrs.cs` e implementação em `src/Tarsys.Backoffice.Infrastructure/Persistence/Comum/Auditoria.cs` (T006 verde)
  > `IAuditoria` (Cqrs.cs) e `Persistence/Comum/Auditoria.cs` (usuário, correlação, `Depois` em JSON); DI na Infrastructure.
- [X] T013 `AvisosProdutos` em `src/Tarsys.Backoffice.Application/Gestao/Produtos/AvisosProdutos.cs`, com a leitura de licenças, módulos e unidades por uma porta da Gestao implementada em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/`; log de cada evento gravado (tipo, destino, empresa, sem corpo) (T007 verde) — Art. X
  > `AvisosProdutos` + porta `IProdutosDaEmpresa` (`Persistence/Gestao/ProdutosDaEmpresa.cs`, AsNoTracking); `IOutbox.Gravar` devolve o `eventId`; o log de cada evento ficou no `OutboxWriter` (tipo, versão, destino, empresa, sem corpo), ponto único de todos os eventos.
- [X] T014 `Revogacao`, `MotivoRevogacao` e a nova assinatura de `IRevogacaoSessoes` em `src/Tarsys.Backoffice.Application/Identidade/Portas.cs`; os 5 chamadores passam o motivo tipado e `acesso.Produtos` capturado antes da mudança (`Acessos.cs`, `PrimeiroAcesso.cs`, `RedefinicaoSenha.cs`); `RevogacaoSessoes` grava `AcessoRevogado` v1 por produto de cliente (sem `BACKOFFICE`), com `revogadoEm` truncado do mesmo `agora` (T008 verde; testes da 003 continuam verdes)
  > `MotivoRevogacao`, `Revogacao`, `RevogacaoProdutos`, `DadosAcessoRevogado` em `Portas.cs`; os 5 chamadores passam motivo tipado e produtos antes da mudança (EditarAcesso captura antes do `Alterar`); `RevogacaoSessoes` grava `AcessoRevogado` v1 por produto de cliente com o mesmo `agora`. Testes da 003 ajustados para `Arg.Is<Revogacao>` (motivo e produtos conferidos).
- [X] T015 Porta `ISessoesDaEmpresa` em `src/Tarsys.Backoffice.Application/Contratos/ISessoesDaEmpresa.cs` e implementação em `src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/SessoesDaEmpresa.cs` (encerra sessões, revoga autorizações e tokens de cada acesso, registro de autenticação `EmpresaDesativada`, sem `AcessoRevogado`) (T009 verde)
  > `SessoesDaEmpresa` encerra sessões, revoga autorizações e tokens de cada acesso e grava `SessaoRevogada` com motivo `EmpresaDesativada`; sem `AcessoRevogado`. DI registrada.

**Checkpoint**: build sem aviso, suíte verde (inclusive a da 003).

---

## Phase 3: User Story 1 — O CRM lê a configuração (P1) 🎯 MVP

**Goal**: `GET /api/v1/tenants/{tenantId}/configuracao?produto=` com ETag e 304, só para o serviço do produto.

**Independent Test**: spec US1.

### Testes primeiro

- [X] T016 [P] [US1] Integração: cenários 1–6 da US1 (200 válido pelo schema com `versao` = `ETag`; 304 com `If-None-Match`, com lista de tags e com `*`; novo `ETag` depois de mudar empresa, unidade, licença; `bot-api` em `CRM` → 403 `PROIBIDO`; empresa inexistente ou sem licença do produto → 404; token de pessoa e de staff → 403; sem token → 401) em `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ConfiguracaoTests.cs`
  > `ConfiguracaoTests` (12 casos): vermelhos num worktree no commit da fase 2 com só os testes (404, endpoint ausente); verdes com a US1. 200 válido pelo schema com `versao` = `ETag` fraco; 304 com tag igual, lista e `*`; novo `ETag` após mudar nome, unidade e licença; `bot-api` em `CRM` 403 `PROIBIDO`; inexistente e sem licença 404; produto ausente/desconhecido 400; token de pessoa e de staff 403; sem token e token inválido 401 `NAO_AUTORIZADO` com `WWW-Authenticate: Bearer`; chave do staff não abre.
- [X] T017 [P] [US1] Integração: conteúdo — só licença cancelada → `status = Cancelada` (a mais recente); unidades desativadas com `ativa = false`; módulos do produto; `limites` vazio; parâmetro de módulo `CRM.` criado no teste aparece com valor resolvido e `escoposPermitidos` com `Tenant`; parâmetro `auth.*` não aparece; `ETag` igual em duas leituras sem mudança, em `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ConfiguracaoConteudoTests.cs` — research R3, R12
  > `ConfiguracaoConteudoTests` (5): mesmo ciclo vermelho → verde. Só canceladas → `Cancelada` da mais recente; vigente vence a cancelada; unidade desativada `ativa = false`; módulos do CRM; `limites` vazio; parâmetro `CRM.` com valor da empresa (e o do sistema na outra), escopos `Sistema`/`Tenant`, sem `auth.*`; ETag igual em duas leituras.

### Implementação

- [X] T018 [US1] `ObterConfiguracaoQuery` + validator + handler em `src/Tarsys.Backoffice.Application/Gestao/Features/Configuracao/ObterConfiguracao.cs` e a projeção (`AsNoTracking`, ordem estável) em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/ConsultaConfiguracao.cs`; ETag por hash (research R3)
  > `ObterConfiguracao.cs` (query, validator, handler, `VersaoConfiguracao` = `W/"base64url(SHA-256[..16])"` do conteúdo sem `versao`/`geradoEm`) e `ConsultaConfiguracao.cs` (AsNoTracking, ordem ordinal em memória).
- [X] T019 [US1] Política `ServicoConfiguracao` (aud, escopo, cliente → produto) em `src/Tarsys.Backoffice.Api/Seguranca/ServicoConfiguracao.cs` e `ConfiguracaoController` em `src/Tarsys.Backoffice.Api/Controllers/Integracao/ConfiguracaoController.cs` (ETag, `If-None-Match`, 304) (T016–T017 verdes)
  > `ServicoConfiguracao` (requisito + handler: `aud` BACKOFFICE, cliente de serviço, escopo; `RespostaDeAutorizacao` dá 401/403 em ProblemDetails só para esta política) e `ConfiguracaoController` (403 para produto de outro serviço, ETag e 304 por comparação fraca). Suíte 547/547, build 0 avisos, format limpo.

**Checkpoint**: US1 sozinha entrega a leitura que o CRM e o Bot precisam.

---

## Phase 4: User Story 2 — Provisionamento (P1)

**Goal**: `TenantProvisionado` v2 ao registrar a licença e pelo reenvio do staff.

### Testes primeiro

- [X] T020 [P] [US2] Integração: cenários 1–4 da US2 (registro grava o evento na transação e o receptor do produto recebe, assinado e válido pelo schema; o outro produto não recebe nada; reprovisionar → 202 com `eventId`, dados atuais, auditado; sem licença `Trial`/`Ativa` ou empresa desativada → 422; registro recusado não grava evento) em `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ProvisionamentoTests.cs`
  > `ProvisionamentoTests` (7): vermelhos antes da implementação (nenhum evento gravado; rota de reenvio 404), verdes depois. Registro do CRM: 1 evento só para o CRM, receptor no host do CRM com assinatura do segredo do CRM e corpo válido pelo schema v2; registro do Bot só para o Bot; registro recusado (409) não grava; reenvio 202 com `eventId` novo, unidade nova no corpo, auditado com o `eventId`; sem licença, suspensa, cancelada ou empresa desativada → 422 `REGRA_NEGOCIO` sem evento nem auditoria; produto desconhecido 400, empresa inexistente 404, sem staff 401.

### Implementação

- [X] T021 [US2] `RegistrarLicencaHandler` chama `AvisosProdutos.ProvisionarAsync` em `src/Tarsys.Backoffice.Application/Gestao/Features/Licencas/Licencas.cs`
  > `RegistrarLicencaHandler` lê a empresa com as unidades (`ILicencaRepositorio.ObterEmpresaAsync`, no lugar de `EmpresaExisteAsync`) e chama `AvisosProdutos.ProvisionarAsync` na transação. Unitários de licença ajustados e conferindo o evento (e nenhum na recusa).
- [X] T022 [US2] `ReprovisionarProdutoCommand` + handler (auditoria explícita) em `src/Tarsys.Backoffice.Application/Gestao/Features/Licencas/ReprovisionarProduto.cs` e `POST /api/v1/empresas/{id}/produtos/{produto}/provisionar` em `src/Tarsys.Backoffice.Api/Controllers/Gestao/StaffLicencasController.cs` (T020 verde)
  > `ReprovisionarProduto.cs` (command, validator, handler com `ObterVigenteAsync` e `IAuditoria` `Gestao.Licenca`/`Reprovisionar` com o `eventId`) + `ReprovisionarProdutoHandlerTests` (8); `POST /api/v1/empresas/{id}/produtos/{produto}/provisionar` → 202 `{eventId}`. `ContratoStaffTests` (contrato da 002) passa a ignorar `/produtos/`, como já ignora `/acessos`: a rota é do contrato da 004 (T037). Suíte 562/562, build 0 avisos, format limpo.

---

## Phase 5: User Story 3 — Acesso revogado em segundos (P1)

**Goal**: `AcessoRevogado` em toda revogação de acesso, para os produtos que o acesso tinha.

### Testes primeiro

- [X] T023 [P] [US3] Integração: cenários 1, 3, 4, 5 e 6 da US3 (desativar → um evento por produto liberado, `motivo = Desativado`, `revogadoEm` sem fração; só CRM → só CRM; alteração que tira o Bot → Bot recebe `Alterado`; senha provisória, redefinida e trocada → `SenhaAlterada`; na troca pela própria pessoa a sessão em uso renova; acesso do staff → nenhum evento; sair, ocioso e reuso de refresh → nenhum evento) em `tests/Tarsys.Backoffice.IntegrationTests/Produtos/AcessoRevogadoTests.cs` — spec FR-011
  > `AcessoRevogadoTests` (8): vermelhos 5/8 no worktree em 17eb036 (antes da T014; os 3 que esperam nenhum evento passam por definição), verdes 8/8. Desativar CRM+Bot: 2 eventos `Desativado`, `revogadoEm` sem fração e igual nos dois, assinados e válidos pelo schema; só CRM; editar só o nome: nenhum, depois remover o Bot: `Alterado` ao CRM e ao TARSYSBOT; senha provisória + troca da pessoa: 2 `SenhaAlterada`, sessão em uso continua; redefinição por link: `SenhaAlterada`; staff, sair, reuso de refresh e ocioso (relógio +121 min): nenhum.
- [X] T024 [P] [US3] Integração: `revogadoEm` coerente com a revogação (FR-012): com `FakeTimeProvider`, token renovado depois da revogação tem `iat >= revogadoEm`; renovação com o refresh antigo recusada, em `tests/Tarsys.Backoffice.IntegrationTests/Produtos/RevogadoEmTests.cs`
  > `ValidadorTokenProduto` (validador de referência: JWKS + `iat < revogadoEm` em segundos) + `RevogadoEmTests` (2): vermelhos 2/2 em 17eb036, verdes 2/2. Desativado: token de antes recusado, refresh antigo 400. Alterado: token de antes recusado, refresh 400, login novo com `iat >= revogadoEm` aceito.

### Implementação

- [X] T025 [US3] Ajustes que os testes pedirem em `RevogacaoSessoes` e nos chamadores (a gravação veio na T014) (T023–T024 verdes)
  > Nenhum ajuste de código: a T014 (fase 2) já cobria todos os cenários; testes verdes sobre a implementação existente. Fluxos do front 07 e 13 atualizados. Suíte 572/572, build 0 avisos, format limpo.

---

## Phase 6: User Story 4 — Configuração alterada (P1)

**Goal**: `ConfiguracaoTenantAlterada` em toda mudança que entra na configuração.

### Testes primeiro

- [X] T026 [P] [US4] Integração: cenários 1–4 da US4 (editar empresa; criar, renomear, desativar, reativar unidade → CRM e Bot; editar, ativar, suspender, reativar, cancelar licença do Bot → só Bot, inclusive cancelamento; empresa só com licença cancelada não recebe; operação recusada não grava; registrar licença não gera este evento) em `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ConfiguracaoAlteradaTests.cs`
  > `ConfiguracaoAlteradaTests` (6): vermelhos 4/6 antes da implementação (sem evento; os 2 que esperam nenhum evento passam por definição), verdes 6/6. Editar empresa: 1 para o CRM e 1 para o Bot, recebido no host do Bot, assinado e válido pelo schema v1; criar, renomear, desativar e reativar unidade: um par a cada operação; licença do Bot editar, ativar, suspender, reativar e cancelar: só o Bot, inclusive no cancelamento; empresa só com licença cancelada do CRM não recebe mais; versão velha (409), validação (400), unidade inexistente (404) e transição inválida da licença: nenhum evento; registrar licença não gera este evento.
- [X] T027 [P] [US4] Integração: valor de parâmetro de módulo de produto com licença → evento para o produto; parâmetro `auth.*` → nenhum evento, em `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ParametroProdutoTests.cs` — research R12
  > `ParametroProdutoTests` (4), com definição criada no teste: vermelhos 2/4, verdes 4/4. `CRM.*` com licença: evento só para o CRM na criação e na alteração do valor; `BOT.*`: só para o Bot; `CRM.*` sem licença do CRM: nenhum; `auth.*`: nenhum.

### Implementação

- [X] T028 [US4] Chamadas a `AvisosProdutos.ConfiguracaoAlteradaAsync` em `EditarEmpresa.cs`, `Unidades.cs` e nos handlers de licença (`Licencas.cs`) em `src/Tarsys.Backoffice.Application/Gestao/Features/` (T026 verde)
  > `AvisosProdutos.ConfiguracaoAlteradaAsync` em `EditarEmpresaHandler` e nos 3 handlers de `Unidades.cs` (só no sucesso); `EditarLicencaHandler` e `MudarStatusLicencaHandler` chamam `ConfiguracaoAlterada(empresa, produto da licença)` via `RegrasLicenca.Avisar`. Unitários ajustados, conferindo o evento e a ausência dele na recusa.
- [X] T029 [US4] Evento no `DefinirValorParametroHandler` quando a definição é de módulo de produto, em `src/Tarsys.Backoffice.Application/Gestao/Features/Parametros/DefinirValorParametro/DefinirValorParametro.cs` (T027 verde)
  > `AvisosProdutos.ParametroAlteradoAsync` (módulo `CRM.` → CRM, `BOT.` → TARSYSBOT, só com licença não cancelada) chamado pelo `DefinirValorParametroHandler` após criar ou alterar o valor; unitário com `CRM.FUNIL` (1 evento) e `BOT.FLUXOS` sem licença (0). Fluxos do front 10, 11 e 12 com a nota de aviso aos produtos. Suíte 585/585, build 0 avisos, format limpo.

---

## Phase 7: User Story 5 — Desativar e reativar a empresa (P1)

**Goal**: empresa desativada derruba todas as sessões e fica bloqueada nos produtos.

### Testes primeiro

- [X] T030 [P] [US5] Integração: cenários 1–5 da US5 (desativar com duas sessões abertas → renovação recusada para as duas, `ConfiguracaoTenantAlterada` por produto, configuração com `ativa = false`, nenhum `AcessoRevogado`, auditado; login recusado com a resposta única; reativar → entra de novo; repetir → 422; registrar licença, criar unidade e criar acesso na desativada → 422; empresa TARSYS → 422) em `tests/Tarsys.Backoffice.IntegrationTests/Produtos/EmpresaDesativadaTests.cs`
  > `EmpresaDesativadaTests` (6): vermelhos 6/6 no worktree em e33edb4 (rota inexistente), verdes 6/6. Desativar com duas sessões (crm-web e bot-web): renovação recusada para as duas, `ConfiguracaoTenantAlterada` 1 para o CRM e 1 para o Bot, nenhum `AcessoRevogado`, configuração com `empresa.ativa = false`, auditoria `Gestao.Empresa` Alterado com a situação nova; login recusado com `CREDENCIAIS_INVALIDAS`; reativar avisa o produto, configuração `ativa = true` e a pessoa entra de novo; repetir a situação 422 `REGRA_NEGOCIO` sem evento; empresa inexistente 404; registrar licença, incluir unidade e criar acesso na desativada 422 (sem `TenantProvisionado`), leitura 200; TARSYS 422; sem staff 401.
- [X] T031 [P] [US5] Integração: licença cancelada → renovação do token daquele produto recusada, do outro produto segue; suspensa → renova (FR-016, research R9) em `tests/Tarsys.Backoffice.IntegrationTests/Oidc/LicencaCanceladaTests.cs`
  > `LicencaCanceladaTests` (2): verdes já em e33edb4, como previsto na research R9 (o `EmitirTokenHandler` já confere a licença a cada emissão); o teste trava o comportamento. Licença do Bot cancelada: renovação do bot-web 400 e do crm-web 200; licença suspensa ainda renova.

### Implementação

- [X] T032 [US5] `MudarSituacaoEmpresaCommand` + validator + handler (usa `ISessoesDaEmpresa` e `AvisosProdutos`) em `src/Tarsys.Backoffice.Application/Gestao/Features/Empresas/MudarSituacaoEmpresa/MudarSituacaoEmpresa.cs` e `POST /api/v1/empresas/{id}/{acao:regex(^(desativar|reativar)$)}` em `src/Tarsys.Backoffice.Api/Controllers/Gestao/StaffEmpresasController.cs`
  > `MudarSituacaoEmpresa.cs` (enum `AcaoEmpresa`, command, validator, handler com `ISessoesDaEmpresa.RevogarTodasAsync` só ao desativar e `AvisosProdutos.ConfiguracaoAlteradaAsync` nos dois casos; TARSYS recusada antes da leitura) + `POST /api/v1/empresas/{id}/desativar` e `/reativar` no `StaffEmpresasController` (duas rotas explícitas, como as de unidade, em vez do regex). `ContratoStaffTests` (002) ignora as duas rotas, que são do contrato da 004. `MudarSituacaoEmpresaHandlerTests` (5).
- [X] T033 [US5] Guardas de empresa desativada em `RegistrarLicencaHandler` (`Licencas.cs`), na inclusão de unidade (`Unidades.cs`) e em `CriarAcessoHandler` (`Acessos.cs`, pela `IGestaoConsulta`) (T030–T031 verdes)
  > Guardas: `RegistrarLicencaHandler` (empresa `Desativada` → 422) e `CriarAcessoHandler` (`EmpresaConsulta.Ativa` → 422); a inclusão de unidade já era recusada pelo domínio (`Empresa.IncluirUnidade`). Unitários novos nos dois handlers. Fluxo 10 do front com a seção desativar e reativar. Suíte 600/600, build 0 avisos, format limpo.

---

## Phase 8: User Story 6 — Reenviar o que falhou (P2)

**Goal**: o staff lista os `Falhou` e reenvia sem mexer no banco.

### Testes primeiro

- [X] T034 [P] [US6] Integração: cenários 1–4 da US6 (lista com filtros e paginação, sem corpo nem conteúdo; reenviar um → `Pendente`, tentativas 0, entregue com o mesmo `eventId`, auditado; reenviar destino → quantidade; item não `Falhou` → 422; inexistente → 404; destino sem itens → 0; e-mail `Falhou` reenviado chega ao Mailpit) em `tests/Tarsys.Backoffice.IntegrationTests/Outbox/ReenvioTests.cs`
  > `ReenvioTests` (11): vermelhos 11/11 antes da implementação (rotas inexistentes), verdes 11/11. Lista filtrada por empresa, destino e tipo, paginada, mais antigas primeiro, com id, tipo, `eventType`, versão, destino, empresa, tentativas e último erro, sem corpo (o marcador do conteúdo não aparece); filtro fora do contrato 400; reenviar um → 204, entregue de novo no host do CRM com o mesmo `eventId`, `Entregue`, auditado (`Comum.Outbox`/`Reenviar`); destino sem configuração → `Pendente`, tentativas 0, próxima imediata; reenviar destino → `quantidade` e só aquele destino volta (o do CRM segue `Falhou`), auditado; destino sem itens → 0, vazio 400; item `Pendente` → 422; inexistente → 404; e-mail `Falhou` reenviado chega ao Mailpit; sem staff 401.

### Implementação

- [X] T035 [US6] Porta `IOutboxAdministracao` em `src/Tarsys.Backoffice.Application/Abstractions/Cqrs.cs`, casos de uso `ListarFalhasOutboxQuery`, `ReenviarOutboxCommand`, `ReenviarOutboxDestinoCommand` em `src/Tarsys.Backoffice.Application/Outbox/` e implementação em `src/Tarsys.Backoffice.Infrastructure/Outbox/OutboxAdministracao.cs`
  > `IOutboxAdministracao` + `ListarFalhasOutboxQuery`, `ReenviarOutboxCommand`, `ReenviarOutboxDestinoCommand` (validators e handlers, auditoria explícita por `IAuditoria`) em `src/Tarsys.Backoffice.Application/Outbox/ReenvioOutbox.cs` (a porta ficou junto dos casos de uso, não em `Cqrs.cs`); `OutboxAdministracao` na Infrastructure sobre o `ComumDbContext` (lista sem `Conteudo`; reenvio muda os registros rastreados na transação: `Pendente`, tentativas 0, próxima agora, sem trava nem `ProcessadoEm`; `UltimoErro` mantido). `ReenvioOutboxHandlerTests` (5).
- [X] T036 [US6] `StaffOutboxController` (`[AdministrativeAccess]`) em `src/Tarsys.Backoffice.Api/Controllers/Comum/StaffOutboxController.cs` (T034 verde)
  > `StaffOutboxController` (`[AdministrativeAccess]`): `GET /api/v1/outbox/falhas`, `POST /api/v1/outbox/{id}/reenviar` (204), `POST /api/v1/outbox/reenviar` (200 `{quantidade}`). Fluxo `docs/front/14-staff-entregas-com-falha.md` novo e índice `docs/front/README.md` atualizado (07, 10, 12, 13, 14). Suíte 616/616, build 0 avisos, format limpo.

---

## Phase 9: Polish & contrato

- [X] T037 [P] Contrato: rotas e métodos gerados no OpenAPI iguais a `contracts/configuracao-api.openapi.yaml` (1 operação) e `contracts/staff-produtos-api.openapi.yaml` (6 operações, com `{acao}` expandido), como o T075 da 003, em `tests/Tarsys.Backoffice.IntegrationTests/Contratos/ContratoProdutosTests.cs` — spec FR-020
  > `Contratos/ContratoProdutosTests` (2) verdes: configuração 1 operação e staff-produtos 6 operações iguais ao OpenAPI gerado, nos dois sentidos. Leitura dos contratos extraída para `Contratos/OperacoesOpenApi.cs` (enum de `{acao}` antes ou depois do método); `ContratoLoginUnicoTests` da 003 segue verde (2).
- [X] T038 [P] Contrato: corpo real da configuração e dos três eventos (capturados no receptor) válidos pelos schemas de `docs/contratos/` em `tests/Tarsys.Backoffice.IntegrationTests/Contratos/ContratoEventosTests.cs` — spec FR-020, SC-003
  > `Contratos/ContratoEventosTests` (3) verdes: configuração CRM e Bot (ativa e desativada), `TenantProvisionado` v2 e `ConfiguracaoTenantAlterada` v1 dos dois produtos e `AcessoRevogado` v1 em cada motivo, capturados no receptor e válidos pelos schemas de `docs/contratos/`.
- [X] T039 "Pronto quando" de ponta a ponta (research R13): `TenantProvisionado` v2 → configuração com o token do `crm-api` → desativar o acesso → `AcessoRevogado` → validador de referência recusa o token com `iat < revogadoEm` e aceita o renovado depois (se a renovação ainda for possível) em `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ProntoQuandoTests.cs` — spec FR-021, SC-001
  > `Produtos/ProntoQuandoTests` (1) verde: provisionado v2 assinado → configuração com o token do `crm-api` → login no CRM aceito → desativar → `AcessoRevogado` assinado → validador recusa `iat < revogadoEm`, refresh recusado → reativado, token novo aceito. Primeira execução falhou por erro do teste (código da empresa vazio), corrigido.
- [X] T040 [P] Fluxos para o front: `docs/front/07`, `10`, `12`, `13` alterados (fecha o **[Spec 004]**) e `docs/front/14-staff-entregas-com-falha.md` novo, no nível da ADR-0012 do CRM (método, URL, headers, schemas, estados, erros); índice `docs/front/README.md` — spec "Fluxos para o front", SC-008
  > Conferidos `docs/front/07`, `10`, `12`, `13` e `14` (novo) e o índice `docs/front/README.md`: rotas e campos batem com a API (revisao.md, T040–T042).
- [X] T041 [P] `specs/004-contrato-com-produtos/aviso-crm-bot.md` (configuração, três eventos, regra §7.5 com `iat < revogadoEm` em segundos, `limites` vazio, catálogo de módulos, destinos e segredos) — spec FR-022; nada enviado sem o OK do Lucas
  > `aviso-crm-bot.md` escrito (configuração, módulos, `limites` vazio, três eventos, regra §7.5 em segundos, retentativas e reenvio, destinos e segredos). Nada enviado: depende do OK do Lucas.
- [X] T042 [P] `docs/contratos/eventos/README.md` (quem emite cada evento, quando e para quem; v1 do `TenantProvisionado` descontinuada, FR-013), `docs/padroes/README.md` (porta `ISessoesDaEmpresa`, `IAuditoria`, `Controllers/Integracao`), `docs/processo/homologacao-render.md` (variáveis `Outbox__Destinos__CRM__*` e `__TARSYSBOT__*`, SQL da 004)
  > `docs/contratos/eventos/README.md` (seção "Quem emite, quando e para quem", v1 descontinuada pela FR-013), `docs/padroes/README.md` (seção da 004) e `docs/processo/homologacao-render.md` (seção 3.2 e nota do `gerar-certificado` sem Postgres local).
- [X] T043 Quickstart executado: suíte, build `-warnaserror`, `dotnet format --verify-no-changes` e o roteiro manual 1–8 num ambiente parecido com o Render (como o T080 da 003), medindo o tempo entre desativar o acesso e o `AcessoRevogado` chegar ao receptor (SC-002: até 1 min)
  > 2026-12-05: build `-warnaserror` 0 avisos, format limpo, `dotnet test` 622/622. Roteiro 1–8 na imagem `tarsys-backoffice:004-local` em Staging (rede Docker, proxy, receptor HMAC): todos os passos ok; SC-002 = 3,5 s. SQL 001→004 num banco vazio, 004 duas vezes, schema idêntico ao migrado pela imagem. Detalhes em revisao.md.
- [X] T044 G5: revisão completa em `specs/004-contrato-com-produtos/revisao.md` (padrões, spec, segurança, testes, contratos); achados bloqueantes resolvidos
  > `revisao.md`: padrões, spec, segurança, testes e contratos; achados: doc do `gerar-certificado` corrigida (testada), dois menores registrados. Nenhum bloqueante.

---

## Dependências

- Phase 1 → Phase 2 → histórias. US1–US6 dependem só da Phase 2 e podem seguir em qualquer ordem; a ordem sugerida é US1 → US2 → US3 → US4 → US5 → US6.
- T039 depende de US1, US2 e US3. T037–T038 depois de todas as rotas e eventos. T043–T044 por último.

## Paralelismo

- Testes `[P]` de cada fase podem ser escritos juntos.
- T040–T042 (documentação) em paralelo com a Phase 9 de testes.

## Estratégia

MVP = Phase 1 + 2 + US1 + US2 + US3 (é o "Pronto quando"). US4–US6 completam o contrato.

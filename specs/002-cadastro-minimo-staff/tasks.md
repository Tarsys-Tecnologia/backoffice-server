# Tasks: Cadastro mínimo do staff

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/staff-api.openapi.yaml](contracts/staff-api.openapi.yaml), [quickstart.md](quickstart.md)

**Tests**: **OBRIGATÓRIOS** (constituição Art. VI). Toda task de código é precedida por uma task de teste que deve FALHAR antes da implementação. Registre a evidência do vermelho sob a task (`> Evidência red: <comando + saída resumida>`).

**Formato**: `- [ ] Txxx [P?] [USn?] descrição com caminho`. Caminhos: `src/Tarsys.Backoffice.{Api,Application,Domain,Infrastructure}/`, `tests/Tarsys.Backoffice.{UnitTests,IntegrationTests,ArchitectureTests}/`.

A US5 (acesso provisório do staff) bloqueia todos os endpoints e por isso está na fase 2.

---

## Phase 1: Setup

- [ ] T001 Opções `StaffOpcoes` (`ChaveProvisoria`) e `CorsOpcoes` (`Origens`) ligadas às seções `Staff` e `Cors` em `src/Tarsys.Backoffice.Api/Seguranca/`; `Staff:ChaveProvisoria` de teste na `BackofficeFactory` (32+ caracteres) — research R7, R10
- [ ] T002 [P] Atualizar `specs/002-cadastro-minimo-staff/quickstart.md` e o `README.md` com o User Secret da chave do staff

---

## Phase 2: Foundational (bloqueia as histórias)

### Testes primeiro

- [ ] T003 [P] Integração: duas transações gravando a mesma chave única → a segunda recebe o `Error` traduzido pelo nome do índice, sem exceção, em `tests/Tarsys.Backoffice.IntegrationTests/Pipeline/UnicidadeTests.cs` — research R2
- [ ] T004 [P] [US5] Integração: em Testes, `X-Chave-Staff` certa → 200 num endpoint de teste com `[AdministrativeAccess]`; errada, curta ou ausente → 401 `NAO_AUTORIZADO` (ProblemDetails) em `tests/Tarsys.Backoffice.IntegrationTests/Seguranca/ChaveStaffTests.cs` — US5-1, US5-2
- [ ] T005 [P] [US5] Integração: em Production (`WithWebHostBuilder` + `UseEnvironment("Production")`), a chave certa → 401 — US5-3, SC-003
- [ ] T006 [P] [US5] Integração: auditoria de um command feito com a chave registra `UsuarioNome = "staff (chave provisória)"` — US5-1
- [ ] T007 [P] Arquitetura: todo controller em `Tarsys.Backoffice.Api.Controllers.Gestao` tem `[AdministrativeAccess]` em `tests/Tarsys.Backoffice.ArchitectureTests/AcessoAdministrativoTests.cs` — Art. II, research R8

### Implementação

- [ ] T008 `IUnidadeDeTrabalho.ConfirmarAsync` devolve `Error?`; `UnidadeDeTrabalho` traduz `PostgresException` `23505` pelo nome do índice (`IX_Empresa_Codigo` → `CODIGO_EMPRESA_DUPLICADO`, `IX_Licenca_Vigente` e `IX_Unidade_EmpresaId_NomeNormalizado` → `CONFLITO`) e desfaz a transação; `TransacaoComportamento` devolve a falha — research R2
- [ ] T009 [US5] `ChaveStaffHandler` (esquema `ChaveStaff`; aceita só em Development/Testes/Staging; `FixedTimeEquals`; chave < 32 caracteres = desligado), política `Staff` (cargo `StaffTarsys`), resposta 401 em ProblemDetails, `AdministrativeAccessAttribute` em `src/Tarsys.Backoffice.Api/Seguranca/` — research R7, R8, FR-014
- [ ] T010 [US5] `UsuarioDoRequest` (`IUsuarioAtual` na API, lê `sub`/`name`/`tenant_id` das claims; sem usuário → `sistema`) substituindo o `UsuarioSistema` no request — research R7
- [ ] T011 [US5] Atualizar `docs/front/00-referencia-comum.md`: header `X-Chave-Staff` (só desenvolvimento e homologação, trocado pelo login na 003), erro 401 — Art. VII

**Checkpoint**: T003–T007 verdes.

---

## Phase 3: User Story 1 — Cadastrar empresa com as unidades (P1) 🎯 MVP

### Testes (escrever antes e ver FALHAR) ⚠️

- [ ] T012 [P] [US1] Unitário: `CodigoEmpresa` normaliza para maiúsculas e recusa fora de `^[A-Z0-9]{3,20}$` (data-model.md `Empresa.Codigo`) em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/CodigoEmpresaTests.cs`
- [ ] T013 [P] [US1] Unitário: `Documento` aceita CPF válido, CNPJ numérico válido e CNPJ alfanumérico válido; recusa dígito verificador errado e pontuação não removida (data-model.md `Empresa.Documento`, research R6) em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/DocumentoTests.cs`
- [ ] T014 [P] [US1] Unitário: `FusoHorario` aceita id IANA e recusa id Windows ou inválido (data-model.md `Empresa.FusoHorario`, research R5)
- [ ] T015 [P] [US1] Unitário: `Empresa.Criar` exige ao menos uma unidade, nasce `Ativa`, unidades ativas; nomes de unidade repetidos (sem diferenciar maiúsculas) recusados (data-model.md `Unidade.Nome`, `Unidade.NomeNormalizado`, `Unidade.Ativa`)
- [ ] T016 [P] [US1] Unitário: handler `CriarEmpresa` → `CODIGO_EMPRESA_DUPLICADO` quando o código existe (inclusive `TARSYS`) em `tests/Tarsys.Backoffice.UnitTests/Application/Gestao/CriarEmpresaHandlerTests.cs`
- [ ] T017 [P] [US1] Integração: `POST /api/v1/empresas` com 2 unidades → 201 + `Location`; auditoria de `Gestao.Empresa` e `Gestao.Unidade`; código em minúsculas gravado em maiúsculas em `tests/Tarsys.Backoffice.IntegrationTests/Gestao/EmpresasTests.cs` — US1-1, SC-004
- [ ] T018 [P] [US1] Integração: código repetido (outra caixa) → 409 `CODIGO_EMPRESA_DUPLICADO`; 10 requisições simultâneas com o mesmo código → exatamente 1 criada e 9 × 409 — US1-2, SC-002
- [ ] T019 [P] [US1] Integração: sem unidades, fuso inválido, código com acento → 400 `VALIDACAO` com `errors` — US1-4, US1-5, edge cases
- [ ] T020 [P] [US1] Integração: seed tem `BACKOFFICE`, `CRM`, `TARSYSBOT` e a empresa `TARSYS` com a unidade "Matriz" — FR-007, FR-012

### Implementação

- [ ] T021 [P] [US1] Value objects `CodigoEmpresa`, `Documento` (CPF/CNPJ numérico e alfanumérico), `FusoHorario` em `src/Tarsys.Backoffice.Domain/Gestao/Empresas/`
- [ ] T022 [US1] Agregado `Empresa` com `Unidade` conforme data-model.md (`Empresa.Id`, `Empresa.Codigo`, `Empresa.Nome`, `Empresa.NomeFantasia`, `Empresa.Documento`, `Empresa.ContatoNome`, `Empresa.ContatoEmail`, `Empresa.ContatoTelefone`, `Empresa.FusoHorario`, `Empresa.Segmento`, `Empresa.Status`, `Empresa.CriadaEm`; `Unidade.Id`, `Unidade.EmpresaId`, `Unidade.Nome`, `Unidade.NomeNormalizado`, `Unidade.Ativa`, `Unidade.CriadaEm`)
- [ ] T023 [P] [US1] `ProdutoTarsys` conforme data-model.md (`ProdutoTarsys.Codigo`, `ProdutoTarsys.Nome`, `ProdutoTarsys.Licenciavel`) em `src/Tarsys.Backoffice.Domain/Gestao/Licencas/`
- [ ] T024 [US1] Configurações Fluent (`IX_Empresa_Codigo` único, `IX_Unidade_EmpresaId_NomeNormalizado` único, `xmin` como concorrência), seed `ProdutoTarsys` + `TARSYS`/"Matriz" e migração `AdicionarEmpresas` em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/`
- [ ] T025 [US1] Porta `IEmpresaRepositorio` (Application) e implementação (Infrastructure)
- [ ] T026 [US1] Caso de uso `CriarEmpresa` (command, validator, handler) em `src/Tarsys.Backoffice.Application/Gestao/Features/Empresas/CriarEmpresa/`
- [ ] T027 [US1] `StaffEmpresasController` (`POST /api/v1/empresas`) com `[AdministrativeAccess]` em `src/Tarsys.Backoffice.Api/Controllers/Gestao/`
- [ ] T028 [US1] `docs/front/10-staff-empresas.md` (criação) no nível do Art. VII: diagrama, estados de tela, schema campo a campo, erros com ProblemDetails e tela

---

## Phase 4: User Story 2 — Registrar o que a empresa contratou (P1)

### Testes ⚠️

- [ ] T029 [P] [US2] Unitário: transições de `Licenca` (tabela do data-model.md, `Licenca.Status`) e `validaAte > validaDe` (`Licenca.ValidaDe`, `Licenca.ValidaAte`) em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/LicencaTests.cs`
- [ ] T030 [P] [US2] Unitário: handler `RegistrarLicenca` → `REGRA_NEGOCIO` para `BACKOFFICE`; `NAO_ENCONTRADO` para empresa inexistente
- [ ] T031 [P] [US2] Integração: licença `Trial` no CRM e no Bot; segunda licença vigente no CRM → 409 `CONFLITO`; depois de cancelar, uma nova é aceita em `tests/Tarsys.Backoffice.IntegrationTests/Gestao/LicencasTests.cs` — US2-1, US2-2
- [ ] T032 [P] [US2] Integração: `ativar`, `suspender`, `reativar`, `cancelar` e transição inválida → 409; `PUT` prorroga `validaAte`; `versao` desatualizada → 409 — US2-3, US2-4, research R3, R4

### Implementação

- [ ] T033 [US2] Agregado `Licenca` conforme data-model.md (`Licenca.Id`, `Licenca.EmpresaId`, `Licenca.Produto`, `Licenca.Plano`, `Licenca.Status`, `Licenca.ValidaDe`, `Licenca.ValidaAte`, `Licenca.CriadaEm`, `Licenca.AlteradaEm`) em `src/Tarsys.Backoffice.Domain/Gestao/Licencas/`
- [ ] T034 [US2] Configuração Fluent (`IX_Licenca_Vigente` único parcial, FKs, `xmin`) e migração `AdicionarLicencas`
- [ ] T035 [US2] Casos de uso `RegistrarLicenca`, `EditarLicenca`, `MudarStatusLicenca` em `src/Tarsys.Backoffice.Application/Gestao/Features/Licencas/`
- [ ] T036 [US2] `StaffLicencasController` (`POST /empresas/{id}/licencas`, `PUT /licencas/{id}`, `POST /licencas/{id}/{acao}`)
- [ ] T037 [US2] `docs/front/12-staff-licencas.md` no nível do Art. VII (inclui a máquina de estados)

---

## Phase 5: User Story 3 — Manter dados e unidades (P2)

### Testes ⚠️

- [ ] T038 [P] [US3] Unitário: `Empresa.DesativarUnidade` na última ativa → `REGRA_NEGOCIO`; renomear para nome já usado → `CONFLITO`
- [ ] T039 [P] [US3] Integração: editar empresa (o código não muda mesmo se vier no corpo), `versao` desatualizada → 409 em `tests/Tarsys.Backoffice.IntegrationTests/Gestao/EmpresasTests.cs` — US1-3, FR-004
- [ ] T040 [P] [US3] Integração: incluir, renomear, desativar e reativar unidade; desativar a última ativa → 422 `REGRA_NEGOCIO` — US3-1, US3-2

### Implementação

- [ ] T041 [US3] Casos de uso `EditarEmpresa`, `IncluirUnidade`, `RenomearUnidade`, `DesativarUnidade`, `ReativarUnidade`
- [ ] T042 [US3] Endpoints `PUT /empresas/{id}` e de unidades no `StaffEmpresasController`
- [ ] T043 [US3] `docs/front/10-staff-empresas.md` (edição) e `docs/front/11-staff-unidades.md`

---

## Phase 6: User Story 4 — Consultar empresas (P2)

### Testes ⚠️

- [ ] T044 [P] [US4] Integração: listagem paginada com busca por código ou nome e filtro por situação; `tamanhoPagina` > 100 → 400; detalhe com unidades, licenças e `versao`; id inexistente → 404; `GET /produtos` em `tests/Tarsys.Backoffice.IntegrationTests/Gestao/ConsultasTests.cs` — US4-1, US4-2, FR-017

### Implementação

- [ ] T045 [US4] Queries `ListarEmpresas`, `ObterEmpresa`, `ListarProdutos` com projeção e `AsNoTracking`
- [ ] T046 [US4] Endpoints `GET /empresas`, `GET /empresas/{id}`, `GET /produtos` (`StaffProdutosController`)
- [ ] T047 [US4] `docs/front/10-staff-empresas.md` (lista e detalhe)

---

## Phase 7: User Story 6 — Homologação online (P1, depende do workspace do Render)

### Testes ⚠️

- [ ] T048 [P] [US6] Integração: com `Cors:Origens` configurado, pré-requisição (`OPTIONS`) da origem permitida recebe os headers CORS; outra origem não — FR-022
- [ ] T049 [P] [US6] Build local da imagem (`docker build`) e `docker run` com `ASPNETCORE_ENVIRONMENT=Staging` contra o Postgres do compose: `/health/ready` 200 — FR-020

### Implementação

- [ ] T050 [US6] `Dockerfile` multi-estágio (sdk:10.0 → aspnet:10.0, usuário `app`, `ASPNETCORE_HTTP_PORTS`) e `.dockerignore` — research R9
- [ ] T051 [US6] Política CORS a partir de `Cors:Origens`; `appsettings.Staging.json` sem segredo (`Banco:AplicarMigracoesAoIniciar=true`, e-mail desligado) — research R9, R10, FR-023
- [ ] T052 [US6] Deploy no Render (workspace do Lucas): Postgres gratuito, web service docker da branch combinada, variáveis de ambiente, health check `/health/ready` — **aguarda o workspace**
- [ ] T053 [US6] `docs/front/00-referencia-comum.md` §1 com a URL de homologação; rodar a seção "Homologação" do quickstart

---

## Phase 8: Polish

- [ ] T054 [P] Conferir as respostas da API contra `contracts/staff-api.openapi.yaml` e os fluxos 10–12 contra a API (Art. VII)
- [ ] T055 [P] Atualizar `docs/padroes/README.md` (pasta `Seguranca/` da API, tradução de unicidade) e o índice de `docs/front/README.md`
- [ ] T056 Gerar e revisar o SQL idempotente da migração (Art. VIII) em `specs/002-cadastro-minimo-staff/sql/`
- [ ] T057 Revisão final com checklist de segurança (chave provisória, dados de contato fora do log, CORS) e conferência de que `Segmento` não entra em nenhuma regra (FR-006, Art. I) em `specs/002-cadastro-minimo-staff/revisao.md` (Art. XI)
- [ ] T058 Rodar o cenário do "Pronto quando" do quickstart

---

## Dependências e ordem

- Setup (1) → Foundational (2, inclui a US5) → histórias.
- **US1** depende da fase 2. **MVP.**
- **US2** depende da US1 (empresa e `ProdutoTarsys`).
- **US3** depende da US1. **US4** depende da US1 (e mostra licenças da US2 quando houver).
- **US6** depende da fase 2 para o código (T048–T051); o deploy (T052–T053) depende do workspace do Render.
- Polish depois das histórias.

## Paralelismo

```text
Fase 2: T003–T007 juntos
US1:    T012–T020 juntos; T021 e T023 em paralelo
US2:    T029–T032 juntos
US3/US4: podem correr em paralelo depois da US1
US6:    T048–T051 podem correr em paralelo com US2–US4
```

## Estratégia

1. MVP: fases 1–2 + US1 (o staff cadastra a empresa do piloto).
2. US2 (licenças `Trial` do piloto) fecha o "Pronto quando".
3. US6 assim que o workspace do Render existir, para o front começar.
4. US3, US4 e o acabamento.

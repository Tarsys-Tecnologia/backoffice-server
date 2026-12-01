# Tasks: Fundação do Backoffice

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/README.md), [quickstart.md](quickstart.md)

**Tests**: **OBRIGATÓRIOS** (constituição Art. VI). Toda task de código é precedida por uma task de teste que deve FALHAR antes da implementação. Registre a evidência do vermelho sob a task (`> Evidência red: <comando + saída resumida>`).

**Pré-condições**: SDK do .NET 10 instalado; pacotes da seção *Pacotes NuGet* do plan.md aprovados (Art. IX); Docker rodando.

**Formato**: `- [ ] Txxx [P?] [USn?] descrição com caminho`. `[P]` = pode rodar em paralelo (arquivos diferentes, sem dependência pendente).

Caminhos: `src/Tarsys.Backoffice.{Api,Application,Domain,Infrastructure}/`, `tests/Tarsys.Backoffice.{UnitTests,IntegrationTests,ArchitectureTests}/`.

---

## Phase 1: Setup

- [X] T001 Criar `Tarsys.Backoffice.sln` com os 4 projetos de `src/` e os 3 de `tests/`, referências conforme as regras de dependência do CRM (Domain → nada; Application → Domain; Infrastructure → Application, Domain; Api → Application, Infrastructure), `global.json` fixando o SDK 10 instalado
- [X] T002 [P] Copiar e adaptar `Directory.Build.props` e `.editorconfig` do `crm-server` para a raiz (warnings como erro, analisadores, `NuGetAudit`) — FR-024
- [X] T003 [P] Adicionar os pacotes aprovados (plan.md, *Pacotes NuGet*) a cada projeto e o `dotnet-ef` como tool local em `dotnet-tools.json` (raiz)
- [X] T004 [P] Criar `docker-compose.yml` (postgres:18 na porta 5433, banco `tarsys_backoffice`; axllent/mailpit 1025/8025) e `.env.example`; garantir `.env` no `.gitignore` — FR-027a, research R15
- [X] T005 [P] Criar `.github/workflows/ci.yml` (ubuntu-latest: restore, `build -warnaserror`, `format --verify-no-changes`, `test` com cobertura) — FR-026

**Checkpoint**: `dotnet build` verde com a solução vazia; `docker compose up -d` sobe banco e Mailpit.

---

## Phase 2: Foundational (bloqueia todas as histórias)

### Testes primeiro

- [X] T006 [P] Testes de arquitetura das dependências entre projetos e "controller só despacha" em `tests/Tarsys.Backoffice.ArchitectureTests/DependenciasTests.cs` — FR-025
  > Evidência red: `dotnet build tests/Tarsys.Backoffice.ArchitectureTests` → CS0234 (namespaces Domain/Application/Infrastructure inexistentes). Prova de que a regra pega violação: classe temporária em Persistence.Identidade usando GestaoDbContext → `FronteiraModulosTests` falhou (1); removida → 0 falhas.
- [X] T007 [P] Testes de arquitetura da fronteira de módulos (Identidade não referencia `Persistence.Gestao` nem `Application.Gestao`, e vice-versa) em `tests/Tarsys.Backoffice.ArchitectureTests/FronteiraModulosTests.cs` — Art. III, FR-025
- [X] T008 [P] Testes unitários de `Result<T>`/`Error` em `tests/Tarsys.Backoffice.UnitTests/Domain/ResultTests.cs`
  > Evidência red: `dotnet build tests/Tarsys.Backoffice.UnitTests` → CS0246 `Result<>`/`Error` inexistentes.
- [X] T009 [P] Testes unitários do dispatcher e da ordem dos decorators (Log → Validacao → Transacao) em `tests/Tarsys.Backoffice.UnitTests/Application/DispatcherTests.cs` — FR-002
  > Evidência red: mesmo build → CS0246 `IDispatcher`, `ICommand<>`, `ICommandHandler<,>` inexistentes.
- [X] T010 Fixture de integração (Testcontainers Postgres + Mailpit, `WebApplicationFactory`, receptor de webhook de teste, command/query de exemplo **só nos testes**) em `tests/Tarsys.Backoffice.IntegrationTests/Infra/`. A `WebApplicationFactory` registra o assembly de testes como *application part*, para o `ExemploController` (só no projeto de testes) responder em `/api/v1/exemplos` e despachar o command e a query de exemplo — research R14
  > Nota: Postgres (Testcontainers), `WebApplicationFactory`, command/query/controller de exemplo e `InicializacaoTests` prontos. Mailpit e receptor de webhook entram em US2/US4, onde são usados.

### Implementação

- [X] T011 [P] `Entity`, `Result<T>`, `Error` em `src/Tarsys.Backoffice.Domain/Abstractions/`
- [X] T012 [P] Abstrações CQRS (`ICommand`, `IQuery`, handlers, `IDispatcher`, `Unit`), `IUsuarioAtual`, `IOutbox`, `IParametros`, `IEnvioEmail`, `IFilaEmail` em `src/Tarsys.Backoffice.Application/Abstractions/`
- [X] T013 Dispatcher copiado do CRM e decorators `Log`, `Validacao`, `Transacao` em `src/Tarsys.Backoffice.Application/{Dispatching,Behaviors}/` — FR-002, research R4
  > Nota: o log do pipeline usa a porta `IRegistroCasoDeUso` (implementada na Infrastructure) para não adicionar Microsoft.Extensions.Logging.Abstractions à Application sem aprovação (Art. IX).
- [X] T014 Conexão e transação compartilhadas por request (`NpgsqlDataSource`, conexão scoped, `UseTransaction` nos contextos) em `src/Tarsys.Backoffice.Infrastructure/Persistence/Conexao/` — research R3
- [X] T015 [P] `ComumDbContext` com `Auditoria` e `OutboxMensagem` mapeados conforme data-model.md — `Auditoria.Id`, `Auditoria.OcorreuEm`, `Auditoria.EmpresaId`, `Auditoria.UsuarioId`, `Auditoria.UsuarioNome`, `Auditoria.Ator`, `Auditoria.Entidade`, `Auditoria.EntidadeId`, `Auditoria.Acao`, `Auditoria.Antes`, `Auditoria.Depois`, `Auditoria.CorrelationId`; `OutboxMensagem.Id`, `OutboxMensagem.Tipo`, `OutboxMensagem.Destino`, `OutboxMensagem.EventType`, `OutboxMensagem.Versao`, `OutboxMensagem.EmpresaId`, `OutboxMensagem.Conteudo`, `OutboxMensagem.CorrelationId`, `OutboxMensagem.CriadoEm`, `OutboxMensagem.Status`, `OutboxMensagem.Tentativas`, `OutboxMensagem.ProximaTentativaEm`, `OutboxMensagem.BloqueadoAte`, `OutboxMensagem.BloqueadoPor`, `OutboxMensagem.ProcessadoEm`, `OutboxMensagem.UltimoErro` e os índices — e migração inicial em `src/Tarsys.Backoffice.Infrastructure/Persistence/Comum/` — FR-006, FR-007
- [X] T016 [P] `IdentidadeDbContext` vazio (schema `identidade`) com migração inicial em `src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/` — FR-006
- [X] T017 [P] `GestaoDbContext` (schema `gestao`) mapeando `comum.Auditoria` e `comum.OutboxMensagem` com `ExcludeFromMigrations()` em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/` — research R3
- [X] T018 Middleware de correlação (`X-Correlation-Id`: até 64 caracteres `[A-Za-z0-9._-]`, senão gera) e middleware de exceção → ProblemDetails `ERRO_INTERNO` sem detalhe em `src/Tarsys.Backoffice.Api/Middlewares/` — FR-003, FR-004, contracts/README.md
- [X] T019 `ResultToHttp` (falha → status do `code` no catálogo `docs/contratos/erros.md`) em `src/Tarsys.Backoffice.Api/Http/ResultToHttp.cs` — FR-003
- [X] T020 Serilog (JSON no console, enrichers `EmpresaId`/`AcessoId`/`CorrelationId`, filtro de dados sensíveis) em `src/Tarsys.Backoffice.Infrastructure/Observabilidade/` e `Program.cs` — FR-021, research R10
  > Nota: JSON no console + CorrelationId no LogContext. `EmpresaId`/`AcessoId` entram com o `IUsuarioAtual` (T028); o teste de logs sem dados sensíveis é o T057.
- [X] T021 `Program.cs`: composição (DI), rotas `/api/v1`, aplicação de migrações só em Development, `TimeProvider` — FR-005, research R16

**Checkpoint**: testes T006–T009 verdes; a API sobe com os três contextos e as migrações aplicadas.

---

## Phase 3: User Story 1 — Um caso de uso atravessa o pipeline e deixa rastro (P1) 🎯 MVP

**Goal**: command válido grava dado + auditoria; inválido → 400 sem gravar; exceção → 500 com rollback; query não audita; correlação ponta a ponta.

**Independent Test**: command de exemplo enviado pela API contra Postgres real.

### Testes (escrever antes e ver FALHAR) ⚠️

- [X] T022 [P] [US1] Integração: command de exemplo válido grava o dado e uma linha de `Auditoria` com quem/quando/entidade/ação/antes/depois em `tests/Tarsys.Backoffice.IntegrationTests/Pipeline/PipelineTests.cs` — cenário US1-1
  > Evidência red: com o interceptor desligado → `CriarExemplo_Valido_...` falhou (sem linha em `comum.Auditoria`). Verde depois de T029–T030.
- [X] T023 [P] [US1] Integração: command inválido → 400 `VALIDACAO` com `errors` e `correlationId`, sem dado nem auditoria, no mesmo arquivo — cenário US1-2
- [X] T024 [P] [US1] Integração: handler que lança exceção → 500 `ERRO_INTERNO` sem stack trace, rollback, erro no log com o mesmo `correlationId` — cenário US1-3
  > Evidência red: sem `ReadFrom.Services` no Serilog → `Expected factory.Logs.ComCorrelacao(correlationId) {empty} to have an item matching ... InvalidOperationException`.
- [X] T025 [P] [US1] Integração: query não grava auditoria e usa `AsNoTracking` — cenário US1-4
- [X] T026 [P] [US1] Integração: `X-Correlation-Id` recebido volta no response, no log e na auditoria; sem header, um novo é gerado — cenário US1-5, FR-004
  > Evidência red: com o interceptor desligado → `CorrelationId_Recebido_...` falhou (sem auditoria com o CorrelationId).
- [X] T027 [P] [US1] Unitário: interceptor exclui campos marcados `.Sensivel()` do antes/depois e não grava auditoria vazia em `tests/Tarsys.Backoffice.UnitTests/Infrastructure/AuditoriaInterceptorTests.cs` — FR-008, edge cases
  > Evidência red: `dotnet build tests/Tarsys.Backoffice.UnitTests` → CS0234 `Persistence.Interceptors` / CS0246 `AuditoriaInterceptor` inexistentes.

### Implementação

- [X] T028 [US1] `IUsuarioAtual` com fallback `sistema` (sem token) em `src/Tarsys.Backoffice.Infrastructure/Seguranca/UsuarioAtual.cs` — FR-009
  > Nota: `UsuarioSistema` (sem token → `sistema`) e `CorrelacaoDeJob` na Infrastructure; `CorrelacaoDoRequest` na API (lê o id do middleware).
- [X] T029 [US1] `AuditoriaInterceptor` e extensão `.Sensivel()` (anotação do EF) gravando `Auditoria` conforme data-model.md (`Auditoria.OcorreuEm`, `Auditoria.UsuarioId`, `Auditoria.UsuarioNome`, `Auditoria.Entidade`, `Auditoria.EntidadeId`, `Auditoria.Acao`, `Auditoria.Antes`, `Auditoria.Depois`, `Auditoria.CorrelationId`) em `src/Tarsys.Backoffice.Infrastructure/Persistence/Interceptors/` — FR-008, research R5
- [X] T030 [US1] Registrar o interceptor nos contextos de módulo e ligar ao decorator `Transacao` — FR-008
- [X] T031 [US1] Atualizar os fluxos da história em `docs/front/`: `00-referencia-comum.md` §5 (formato final do ProblemDetails) — Art. VII
  > Feito: `docs/front/00-referencia-comum.md` §5 — `detail` nunca vem em `ERRO_INTERNO`; `X-Correlation-Id` volta em toda resposta.

**Checkpoint**: T022–T027 verdes. SC-004 demonstrável.

---

## Phase 4: User Story 2 — Um evento chega ao produto, assinado, mesmo se o produto cair (P1)

**Goal**: outbox na transação; worker entrega assinado; retentativa; `Falhou` com log e métrica; trava entre instâncias; limpeza de 30 dias.

**Independent Test**: receptor de teste valida a assinatura do evento gravado pelo command de exemplo.

### Testes (escrever antes e ver FALHAR) ⚠️

- [X] T032 [P] [US2] Unitário: assinatura HMAC-SHA256 sobre `timestamp + "." + corpo`, igual à do transporte do CRM, em `tests/Tarsys.Backoffice.UnitTests/Infrastructure/AssinaturaWebhookTests.cs` — FR-011, research R7
  > Evidência red: `dotnet build tests/Tarsys.Backoffice.UnitTests` → CS0234 `Infrastructure.Outbox` inexistente. Vetor HMAC calculado fora do .NET (Node).
- [X] T033 [P] [US2] Unitário: política de retentativa (1 min, 5 min, 15 min, 1 h, 6 h; 4xx exceto 408/429 → `Falhou`; 5ª falha → `Falhou`) com `FakeTimeProvider` em `tests/Tarsys.Backoffice.UnitTests/Infrastructure/PoliticaRetentativaTests.cs` — FR-011
  > Interpretação registrada: 1ª tentativa + 5 retentativas (1 min, 5 min, 15 min, 1 h, 6 h); a 6ª falha vira `Falhou`. O texto do CRM ("depois da 5ª falha") conta só as retentativas — confirmar com o CRM.
- [X] T034 [P] [US2] Integração: command grava evento na outbox e o worker entrega com os 5 headers e assinatura válida em < 10 s em `tests/Tarsys.Backoffice.IntegrationTests/Outbox/EntregaWebhookTests.cs` — cenário US2-1, SC-001
  > Evidência red: `dotnet build tests/Tarsys.Backoffice.IntegrationTests` → CS0246 `IOutbox`/`ProcessadorOutbox` inexistentes. O receptor de teste é um `HttpMessageHandler` em memória (sem porta de rede).
- [X] T035 [P] [US2] Integração: command que falha depois de gravar evento → nada na outbox — cenário US2-2
- [X] T036 [P] [US2] Integração: receptor 5xx/timeout → retentativas; ao voltar, entrega; 4xx → `Falhou` com log de erro (sem conteúdo) e métrica `backoffice.outbox.falhou` — cenários US2-3, US2-4, SC-002, FR-011a
- [X] T037 [P] [US2] Integração: dois workers no mesmo banco entregam cada evento uma vez; reserva vencida é retomada por outra instância em `tests/Tarsys.Backoffice.IntegrationTests/Outbox/TravaEntreInstanciasTests.cs` — cenário US2-5, FR-012
  > Evidência red: sem `FOR UPDATE SKIP LOCKED` e sem o filtro da reserva → `Expected n to be 1, but found 2` (eventos entregues em dobro). Restaurado → verde.
- [X] T038 [P] [US2] Integração: destino não configurado mantém `Pendente` com log de aviso — edge case
- [X] T039 [P] [US2] Integração: limpeza apaga `Entregue` com mais de 30 dias, mantém `Falhou`, os recentes e **não toca `comum.Auditoria`** (FR-012b) em `tests/Tarsys.Backoffice.IntegrationTests/Outbox/LimpezaOutboxTests.cs` — FR-012a

### Implementação

- [X] T040 [US2] `OutboxWriter` (`IOutbox.Gravar`) adicionando `OutboxMensagem` ao contexto do caso de uso, conforme data-model.md (`OutboxMensagem.Tipo`, `OutboxMensagem.Destino`, `OutboxMensagem.EventType`, `OutboxMensagem.Versao`, `OutboxMensagem.EmpresaId`, `OutboxMensagem.Conteudo`, `OutboxMensagem.CorrelationId`, `OutboxMensagem.CriadoEm`, `OutboxMensagem.Status`, `OutboxMensagem.ProximaTentativaEm`) em `src/Tarsys.Backoffice.Infrastructure/Outbox/` — FR-010
- [X] T041 [US2] `ReservaOutbox` com `FOR UPDATE SKIP LOCKED` e prazo de 1 min (`OutboxMensagem.BloqueadoAte`, `.BloqueadoPor`) — FR-012, research R6
- [X] T042 [US2] `AssinaturaWebhook` e `HttpClient` tipado com timeout de 10 s; destinos e segredos por configuração/secret (aceitando 2 segredos) — FR-011, FR-013
- [X] T043 [US2] `OutboxWorker` (`BackgroundService`): reserva, entrega, aplica a política e grava conforme data-model.md `OutboxMensagem.Status`, `OutboxMensagem.Tentativas`, `OutboxMensagem.ProximaTentativaEm`, `OutboxMensagem.UltimoErro` (sem conteúdo) e `OutboxMensagem.ProcessadoEm` — FR-011
  > Nota: `OutboxWorker` e `LimpezaOutboxWorker` (BackgroundService) ficam na API, porque a Infrastructure não tem o pacote de hosting aprovado; a lógica (`ProcessadorOutbox`, `LimpezaOutbox`) fica na Infrastructure.
- [X] T044 [US2] Log de erro e `Meter` `Tarsys.Backoffice` com o instrumento `backoffice.outbox.falhou`; OpenTelemetry (traces ASP.NET Core, HttpClient, Npgsql; OTLP só se configurado) em `src/Tarsys.Backoffice.Infrastructure/Observabilidade/` — FR-011a, FR-023
  > Nota: contador `backoffice.outbox.falhou` (meter `Tarsys.Backoffice`) com tags tipo/destino; OTLP só com `OTEL_EXPORTER_OTLP_ENDPOINT`.
- [X] T045 [US2] `LimpezaOutbox` diária com `Outbox:RetencaoEntreguesDias` (padrão 30), em lotes de 1.000 — FR-012a, research R13

**Checkpoint**: T032–T039 verdes. SC-001 e SC-002 demonstráveis.

---

## Phase 5: User Story 3 — Regras de sessão lidas como parâmetro (P2)

**Goal**: catálogo com os 12 `auth.*` em seed; leitura Empresa → Sistema; gravação recusa fora da faixa.

**Independent Test**: ler `auth.sessao.privilegiada.ociosoMinutos` com e sem valor da empresa; gravar fora da faixa.

### Testes (escrever antes e ver FALHAR) ⚠️

- [X] T046 [P] [US3] Unitário: regras de `ParametroDefinicao`/`ParametroValor` (tipo, faixa, escopo permitido) em `tests/Tarsys.Backoffice.UnitTests/Domain/ParametrosTests.cs`
  > Evidência red: `dotnet build tests/Tarsys.Backoffice.UnitTests` → CS0234 `Domain.Gestao` / `Application.Gestao` inexistentes.
- [X] T047 [P] [US3] Unitário: handler `DefinirValorParametro` → `PARAMETRO_FORA_DA_FAIXA` fora do mínimo/máximo em `tests/Tarsys.Backoffice.UnitTests/Application/DefinirValorParametroHandlerTests.cs` — cenário US3-4
  > Evidência red: mesmo build → CS0246 `DefinirValorParametroHandler` / `IParametroRepositorio` inexistentes.
- [X] T048 [P] [US3] Integração: após migrações, existem as 12 definições `auth.*` com padrões e faixas da tabela de seed; rodar de novo não duplica nem altera valores por empresa em `tests/Tarsys.Backoffice.IntegrationTests/Parametros/SeedParametrosTests.cs` — cenários US3-1, US3-5
  > Evidência red: CS0234 no build de integração (tipos inexistentes). Ajuste do próprio teste: o Postgres mostra boolean como `t` em `concat_ws`; a consulta passou a usar `"SomenteStaff"::text`.
- [X] T049 [P] [US3] Integração: empresa sem valor lê o padrão; com valor lê o dela; chave inexistente lança exceção; gravação é auditada em `tests/Tarsys.Backoffice.IntegrationTests/Parametros/LeituraParametrosTests.cs` — cenários US3-2, US3-3, SC-003

### Implementação

- [X] T050 [P] [US3] `ParametroDefinicao` e `ParametroValor` em `src/Tarsys.Backoffice.Domain/Gestao/Parametros/` conforme data-model.md (`ParametroDefinicao.Id`, `ParametroDefinicao.Chave`, `ParametroDefinicao.Tipo`, `ParametroDefinicao.ValorPadrao`, `ParametroDefinicao.Modulo`, `ParametroDefinicao.EscoposPermitidos`, `ParametroDefinicao.Descricao`, `ParametroDefinicao.Minimo`, `ParametroDefinicao.Maximo`, `ParametroDefinicao.ValoresPermitidos`, `ParametroDefinicao.SomenteStaff`; `ParametroValor.Id`, `ParametroValor.DefinicaoId`, `ParametroValor.Escopo`, `ParametroValor.EscopoId`, `ParametroValor.Valor`, `ParametroValor.AlteradoEm`)
- [X] T051 [US3] Configurações Fluent conforme data-model.md (`ParametroDefinicao.Chave` única, `ParametroDefinicao.ValorPadrao` e `ParametroValor.Valor` em jsonb, `ParametroDefinicao.EscoposPermitidos` como array, índice único `ParametroValor.DefinicaoId` + `ParametroValor.Escopo` + `ParametroValor.EscopoId`) e migração com `HasData` dos 12 `auth.*` (tabela de seed do data-model.md) em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/` — FR-017, FR-018
  > Migração `AdicionarParametros` (Gestao): só `CreateTable`, índices e `InsertData` no Up (aditiva, Art. VIII).
- [X] T052 [US3] `Parametros` (`IParametros.ObterAsync<T>`) resolvendo Empresa → Sistema em `src/Tarsys.Backoffice.Infrastructure/Parametros/` — FR-019
- [X] T053 [US3] Caso de uso `DefinirValorParametro` (command, validator, handler), sem endpoint, em `src/Tarsys.Backoffice.Application/Gestao/Features/Parametros/DefinirValorParametro/` — FR-019, FR-020
  > Nota: chave inexistente na gravação → `NAO_ENCONTRADO` (entrada do usuário); na leitura → `KeyNotFoundException` (erro de programação, edge case da spec).

**Checkpoint**: T046–T049 verdes. SC-003 demonstrável.

---

## Phase 6: User Story 4 — E-mail enviado por configuração (P2)

**Goal**: `IEnvioEmail` SMTP (Gmail/Brevo por configuração); modo imediato e modo fila com conteúdo cifrado; nada do corpo no log.

**Independent Test**: envio para o Mailpit em container.

### Testes (escrever antes e ver FALHAR) ⚠️

- [X] T054 [P] [US4] Integração: envio imediato chega ao Mailpit com remetente, destinatário, assunto e corpo em `tests/Tarsys.Backoffice.IntegrationTests/Email/EnvioImediatoTests.cs` — cenário US4-1
  > Evidência red: `dotnet build tests/Tarsys.Backoffice.IntegrationTests` → CS0234 `Infrastructure.Email` / CS0246 `MensagemEmail` inexistentes. Mailpit sobe junto com o Postgres na fixture.
- [X] T055 [P] [US4] Integração: SMTP fora do ar → `Result` de erro, log sem conteúdo, aplicação de pé — cenário US4-2
- [X] T056 [P] [US4] Integração: e-mail pela fila fica na outbox com `Conteudo` cifrado e é entregue quando o SMTP volta; erro SMTP 5xx → `Falhou` em `tests/Tarsys.Backoffice.IntegrationTests/Email/FilaEmailTests.cs` — cenário US4-4, FR-016a, contracts/outbox-email.md
  > Evidência red (cifra): com a cifra trocada por identidade → `Fila_GravaCifradoNaOutbox_...` falhou (conteúdo legível no banco). Erro SMTP 5xx → Falhou coberto no unitário `ClassificadorSmtpTests` (o Mailpit não simula 5xx sem o modo chaos).
- [X] T057 [P] [US4] Integração: nenhum log dos testes contém corpo de e-mail, senha SMTP ou segredo HMAC em `tests/Tarsys.Backoffice.IntegrationTests/Seguranca/LogsSemDadosSensiveisTests.cs` — cenário US4-3, SC-006, FR-016

### Implementação

- [X] T058 [US4] `EnvioEmailSmtp` (MailKit) com `Email:Smtp:*` e `Email:Remetente` por configuração em `src/Tarsys.Backoffice.Infrastructure/Email/` — FR-014, FR-015, research R8
  > Nota: falha do envio imediato devolve o código interno `ENVIO_EMAIL_FALHOU`; HTTP e texto de tela entram na 003 (catálogo e docs/front).
- [X] T059 [US4] `CifraConteudoEmail` (Data Protection, propósito `Tarsys.Backoffice.Email.v1`, chaves em diretório configurável) e `FilaEmail` (`IFilaEmail.Enfileirar` → `OutboxMensagem` `Tipo = Email`) — FR-016a
  > Nota: `ICifra` é porta da Infrastructure, implementada na API (`CifraDataProtection`), porque o Data Protection é do ASP.NET Core; chaves em `DataProtection:DiretorioChaves` (dev: `.keys/`, ignorada pelo git).
- [X] T060 [US4] Ramo `Email` no `OutboxWorker` (decifra, envia, classifica erro SMTP temporário/permanente) — FR-016a

**Checkpoint**: T054–T057 verdes.

---

## Phase 7: User Story 5 — O serviço sobe, se mostra saudável e é verificado a cada PR (P3)

**Goal**: `/health`, `/health/ready`, OpenAPI só fora de produção, CI verde.

**Independent Test**: health com banco no ar e fora; CI num PR.

### Testes (escrever antes e ver FALHAR) ⚠️

- [X] T061 [P] [US5] Integração: `/health` 200 sem consultar banco; `/health/ready` 200 com banco e 503 sem banco, corpo conforme `contracts/health.openapi.yaml`, em `tests/Tarsys.Backoffice.IntegrationTests/Saude/HealthTests.cs` — cenários US5-1, US5-2
  > Evidência red: antes da implementação → `Expected resposta.StatusCode to be OK, but found NotFound` (5 de 5 falhando).
- [X] T062 [P] [US5] Integração: `/openapi/v1.json` 200 em Development e 404 em Production em `tests/Tarsys.Backoffice.IntegrationTests/Saude/OpenApiTests.cs` — FR-027
  > Evidência red: mesmo run → `/openapi/v1.json` 404 em Testes.

### Implementação

- [X] T063 [US5] Health checks (`/health` sem dependências; `/health/ready` com o check do EF Core; detalhes só fora de produção) em `src/Tarsys.Backoffice.Api/Program.cs` — FR-022, research R11
  > Nota: `Banco:AplicarMigracoesAoIniciar` (padrão: Development e Testes) permite subir a API sem banco para testar o 503.
- [X] T064 [US5] OpenAPI nativo em `/openapi/v1.json` só fora de produção — FR-027, research R12
- [X] T065 [US5] Abrir PR de teste e confirmar que a CI falha com warning, teste quebrado e violação de arquitetura, e passa sem eles (registrar em `specs/001-fundacao/revisao.md`) — SC-005
  > Feito localmente (aviso, teste quebrado, arquitetura, formatação) — ver [revisao.md](revisao.md). Confirmação no GitHub Actions no primeiro PR da branch.

**Checkpoint**: T061–T062 verdes; CI verde no PR da feature.

---

## Phase 8: Polish & Cross-Cutting

- [X] T066 [P] `README.md` da raiz e `quickstart.md` conferidos contra o que foi implementado (porta, comandos, pré-requisitos)
  > Feito: `README.md` da raiz criado; `quickstart.md` com o passo do User Secrets e o perfil https.
- [X] T067 [P] `docs/padroes/README.md` com os nomes reais de projetos e pastas e a regra de retenção (auditoria e registro de autenticação por no mínimo 6 meses, sem limpeza na 001); `docs/processo/README.md` se o processo mudou — FR-028, FR-012b
  > Feito: nomes reais de projetos e pastas, transação única, o que fica na API, retenção e testes.
- [X] T068 [P] `docs/front/00-referencia-comum.md` §1 com a porta de desenvolvimento `https://localhost:5001` e índice em `docs/front/README.md` conferido — Art. VII
  > Feito: porta `https://localhost:5001` (e `http://localhost:5000`) como definida; README do docs/front atualizado.
- [X] T069 Conferir `docs/front/` contra a API implementada (endpoints, campos, erros) — Art. VII
  > Conferido: a 001 não tem endpoint de front; ProblemDetails e `X-Correlation-Id` no `00-referencia-comum.md` batem com a implementação.
- [X] T070 Revisar o SQL idempotente das migrações (`dotnet ef migrations script --idempotent`) e anexar ao PR — Art. VIII
  > Feito: scripts em `specs/001-fundacao/sql/`, revisados (só aditivos) — ver revisao.md.
- [X] T071 Revisão final (G4/G5) com checklist de segurança (Art. XI) e registro em `specs/001-fundacao/revisao.md`
  > Feito: checklist em revisao.md; corrigido o nível de log do ASP.NET Core (query string); 4 pendências levadas para a 003/deploy.
- [X] T072 Rodar os cenários do `quickstart.md` manualmente
  > Feito em 2026-12-01: todos os cenários passaram — ver revisao.md.

---

## Dependências e ordem

- **Setup (1)** → **Foundational (2)** → histórias.
- **US1 (P1)**: depende só da fase 2. **MVP.**
- **US2 (P1)**: depende da fase 2; usa o command de exemplo da US1 nos testes de integração (pode começar em paralelo com a US1 pelos unitários T032–T033).
- **US3 (P2)**: depende da fase 2 e do interceptor da US1 (T029) para o teste de auditoria em T049.
- **US4 (P2)**: depende da US2 (worker e outbox) para o modo fila; o modo imediato (T054, T055, T058) só da fase 2.
- **US5 (P3)**: depende da fase 2.
- **Polish (8)**: depois das histórias desejadas.

## Paralelismo (exemplos)

```text
Fase 2:  T006, T007, T008, T009 juntos; depois T011, T012, T015, T016, T017 juntos
US1:     T022–T027 juntos (testes); T028 e T029 em sequência
US2:     T032–T039 juntos (testes); T040 → T041 → T042 → T043; T044 e T045 em paralelo
US3:     T046–T049 juntos; T050 em paralelo com T051
US5:     pode rodar em paralelo com US3/US4 depois da fase 2
```

## Estratégia

1. **MVP:** fases 1, 2 e US1 → o modelo de caso de uso que a feature 002 vai copiar.
2. Depois US2 (outbox, pré-requisito da 004) e US3 (parâmetros, pré-requisito da 003).
3. US4 (e-mail, pré-requisito da 003) e US5 (saúde e CI) fecham a feature.
4. Cada história termina com seus testes verdes e pode ir num PR de implementação separado (CONTRIBUTING do CRM).

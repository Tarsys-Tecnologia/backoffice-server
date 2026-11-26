# Implementation Plan: Fundação do Backoffice

**Branch**: `001-fundacao` | **Date**: 2026-11-26 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/001-fundacao/spec.md` (aprovada no G1 em 2026-11-26)

**Status**: Plano e tasks aprovados no G2 em 2026-11-26 (Lucas)

## Summary

Criar a base do Backoffice sem nenhuma regra de login ou cadastro: solução .NET 10 com Controllers + CQRS (dispatcher do CRM), um contexto de banco por módulo (`identidade`, `gestao`, `comum`) na mesma transação, auditoria por interceptor, outbox com worker que entrega webhooks assinados (HMAC, transporte do CRM) e e-mails da fila com trava entre instâncias, envio de e-mail imediato e pela fila (MailKit/SMTP, Gmail ou Brevo por configuração), catálogo de parâmetros com os 12 `auth.*` em seed, observabilidade (Serilog, OpenTelemetry, métrica de falhas), health checks, Compose de desenvolvimento e CI no GitHub Actions. Decisões em [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10 (LTS). SDK 10.0.404 instalado na máquina do Lucas em 2026-11-26 (runtime 10.0.15); fixado em `global.json` na T001 ([R1](research.md#r1-versão-do-net)).

**Primary Dependencies**: ASP.NET Core (Controllers), EF Core + Npgsql, FluentValidation, Serilog, OpenTelemetry, MailKit, ASP.NET Core Data Protection. Identity e OpenIddict **não** entram na 001 (só na 003). Lista completa de pacotes para aprovação: seção *Pacotes NuGet* abaixo.

**Storage**: PostgreSQL 18, banco `tarsys_backoffice`, schemas `identidade` (vazio na 001), `gestao` (parâmetros) e `comum` (auditoria e outbox) — [data-model.md](data-model.md).

**Testing**: xUnit + NSubstitute + Testcontainers (PostgreSQL e Mailpit) + `WebApplicationFactory`; asserções com **AwesomeAssertions** [Lucas, 26/11]; testes de arquitetura com NetArchTest. Nomes `Metodo_Cenario_ResultadoEsperado` em português.

**Target Platform**: Linux (Docker em VPS). Desenvolvimento em Windows com Docker Desktop.

**Project Type**: web-service (API REST; servidor OpenID Connect a partir da 003; monólito modular Identidade/Gestao).

**Performance Goals**: evento gravado chega ao receptor em menos de 10 s (SC-001); worker verifica a fila a cada 5 s **[Builder]**.

**Constraints**: uma instância no MVP, código seguro para várias (FR-012); nenhum segredo no repositório; logs sem dado sensível; build sem warnings.

**Scale/Scope**: piloto com uma empresa e dezenas de usuários; outbox de centenas de eventos por dia. Sem requisito de alta escala.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.* Resultado: **passa**, antes e depois do desenho.

- [x] **Art. I** Núcleo genérico: nada por cliente; a 001 é infraestrutura comum. `Segmento` nem existe ainda.
- [x] **Art. II** Isolamento entre empresas: a 001 não tem endpoint de negócio. `ParametroValor` guarda `EscopoId` = `EmpresaId`, e a leitura sempre recebe a empresa explicitamente. A base para o filtro por `tenant_id` (`IUsuarioAtual`) nasce aqui; os testes de isolamento entram com os primeiros endpoints (002, 005).
- [x] **Art. III** Dois módulos: um contexto por schema, sem FK entre schemas; `comum` mapeado com `ExcludeFromMigrations` nos módulos ([R3](research.md#r3-um-contexto-de-banco-por-módulo-na-mesma-transação)); testes de arquitetura da fronteira (FR-025).
- [x] **Art. IV** Configuração: os 12 `auth.*` como `ParametroDefinicao`, com padrão e faixa, `SomenteStaff`. O que vai em `appsettings` é só infraestrutura (conexão, SMTP, destinos de webhook, retenção da outbox).
- [x] **Art. V** Controllers finos + CQRS: dispatcher do CRM com decorators `Log → Validacao → Transacao`; sem Minimal APIs (health checks e OpenAPI usam o mapeamento nativo do ASP.NET Core, que não é endpoint de negócio — ver *Complexity Tracking*).
- [x] **Art. VI** Test-first: toda task de código começa com teste falhando; integração com Testcontainers para pipeline, outbox, trava, e-mail e parâmetros ([quickstart](quickstart.md)).
- [x] **Art. VII** Contratos: [contracts/](contracts/README.md) (health em OpenAPI, e-mail na fila); transporte de webhook e ProblemDetails por referência. Nenhum evento novo para o CRM e o Bot. **Fluxos para o front:** nenhum fluxo novo; atualizar `docs/front/00-referencia-comum.md` §1 (porta de desenvolvimento `5001`) e §5 (formato final do ProblemDetails) no PR da implementação.
- [x] **Art. VIII** Migrações só aditivas: migrações iniciais por contexto, com SQL idempotente revisado no PR.
- [x] **Art. IX** Pacotes: lista abaixo **aprovada pelo Lucas em 2026-11-26**. Nenhum pacote fora dela sem nova aprovação.
- [x] **Art. X** Observabilidade: Serilog JSON com `EmpresaId`, `AcessoId`, `CorrelationId`; OpenTelemetry (traces + métrica `backoffice.outbox.falhou`); erros do catálogo.
- [x] **Art. XI** Segurança/LGPD: segredos só em secret de ambiente; conteúdo de e-mail cifrado na outbox; corpo de e-mail e segredos fora do log (teste SC-006); auditoria por interceptor com campos sensíveis excluídos.
- [x] **Art. XII** Gates G1–G7: G1 aprovado (2026-11-26); G2 = este plano + tasks + analyze; CI no GitHub Actions (G6).

## Pacotes NuGet (Art. IX)

**Aprovados pelo Lucas em 2026-11-26**, com AwesomeAssertions para as asserções. Pacote fora desta lista continua exigindo aprovação.

Versão: a estável mais recente compatível com .NET 10 no momento da implementação, registrada no PR.

| Projeto | Pacote | Para quê | Licença |
|---|---|---|---|
| Api | `Microsoft.AspNetCore.OpenApi` | Documento OpenAPI fora de produção | MIT (Microsoft) |
| Api | `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` | `/health/ready` verificando o banco | MIT (Microsoft) |
| Api | `Serilog.AspNetCore` | Logs estruturados | Apache 2.0 |
| Api | `OpenTelemetry.Extensions.Hosting`, `.Instrumentation.AspNetCore`, `.Instrumentation.Http`, `.Exporter.OpenTelemetryProtocol` | Traces e métricas | Apache 2.0 |
| Application | `FluentValidation`, `FluentValidation.DependencyInjectionExtensions` | Validação dos commands | Apache 2.0 |
| Infrastructure | `Microsoft.EntityFrameworkCore`, `Npgsql.EntityFrameworkCore.PostgreSQL` | Acesso ao banco | MIT / PostgreSQL |
| Infrastructure | `Microsoft.EntityFrameworkCore.Design` | Gerar migrações (só ferramenta, `PrivateAssets=all`) | MIT (Microsoft) |
| Infrastructure | `Npgsql.OpenTelemetry` | Traces das consultas | PostgreSQL |
| Infrastructure | `MailKit` | Envio SMTP (Gmail, Brevo) | MIT |
| Testes | `Microsoft.NET.Test.Sdk`, `xunit.v3`, `xunit.runner.visualstudio` | Executar testes | MIT / Apache 2.0 |
| Testes | `NSubstitute` | Dublês | BSD |
| Testes | `Testcontainers.PostgreSql` | Postgres real nos testes (Mailpit pelo container genérico do mesmo pacote base) | MIT |
| Testes | `Microsoft.AspNetCore.Mvc.Testing` | `WebApplicationFactory` | MIT (Microsoft) |
| Testes | `Microsoft.Extensions.TimeProvider.Testing` | Controlar o relógio (retentativas, reserva, limpeza) | MIT (Microsoft) |
| Testes | `NetArchTest.Rules` | Testes de arquitetura | MIT |
| Testes | `coverlet.MTP` (no lugar do `coverlet.collector`, que não funciona com o Microsoft Testing Platform do xUnit v3 no .NET 10) [Lucas, 26/11] | Cobertura na CI | MIT |
| Testes | `AwesomeAssertions` | Asserções legíveis (sintaxe do FluentAssertions) | Apache 2.0 |
| Ferramenta | `dotnet-ef` (tool local) | Migrações | MIT (Microsoft) |

**FluentAssertions → AwesomeAssertions:** a partir da versão 8 o FluentAssertions passou a ter licença comercial paga. O Backoffice usa o **AwesomeAssertions** (fork da 7, mesma sintaxe, Apache 2.0) [Lucas, 26/11]; a stack da constituição foi corrigida (versão 1.1.1). **Pendente:** avisar o CRM e o Bot, que ainda citam FluentAssertions ([R14](research.md#r14-testes)).

Também fica de fora `Microsoft.Extensions.Logging.Abstractions` na Application: o log do pipeline usa a porta `IRegistroCasoDeUso`, implementada na Infrastructure [Lucas, 26/11].

Fica de fora de propósito: MediatR (dispatcher próprio), Swashbuckle/Scalar (sem interface visual por padrão), SDK do Brevo (SMTP basta), WireMock (receptor de teste próprio).

## Project Structure

### Documentation (this feature)

```text
specs/001-fundacao/
├── spec.md
├── plan.md              # este arquivo
├── research.md          # Fase 0
├── data-model.md        # Fase 1
├── quickstart.md        # Fase 1
├── contracts/           # Fase 1: README.md, health.openapi.yaml, outbox-email.md
├── checklists/requirements.md
└── tasks.md             # Fase 2 (/speckit-tasks — ainda não criado)
```

### Source Code (repository root)

```text
Tarsys.Backoffice.sln
Directory.Build.props                 # igual ao do CRM (warnings como erro, analisadores, NuGetAudit)
.editorconfig
docker-compose.yml                    # postgres:18 (5433) + mailpit (1025/8025)
.env.example
.github/workflows/ci.yml

src/Tarsys.Backoffice.Api/
├── Controllers/                      # vazio na 001 (só o de exemplo nos testes)
├── Middlewares/                      # CorrelationId, exceção → ProblemDetails
├── Http/ResultToHttp.cs
└── Program.cs                        # composição, health, OpenAPI, Serilog, OpenTelemetry

src/Tarsys.Backoffice.Application/
├── Abstractions/                     # ICommand, IQuery, handlers, IDispatcher, IUsuarioAtual,
│                                     # IParametros, IEnvioEmail, IFilaEmail, IOutbox
├── Behaviors/                        # Log, Validacao, Transacao
├── Dispatching/
└── Gestao/Features/Parametros/DefinirValorParametro/

src/Tarsys.Backoffice.Domain/
├── Abstractions/                     # Entity, Result, Error
└── Gestao/Parametros/                # ParametroDefinicao, ParametroValor

src/Tarsys.Backoffice.Infrastructure/
├── Persistence/
│   ├── Conexao/                      # conexão e transação compartilhadas por request
│   ├── Identidade/IdentidadeDbContext.cs (+ Migrations/)
│   ├── Gestao/GestaoDbContext.cs, Configurations/, Migrations/ (seed auth.*)
│   ├── Comum/ComumDbContext.cs, Configurations/, Migrations/
│   └── Interceptors/AuditoriaInterceptor.cs
├── Outbox/                           # OutboxWriter, OutboxWorker, ReservaOutbox, AssinaturaWebhook, LimpezaOutbox
├── Email/                            # EnvioEmailSmtp (MailKit), FilaEmail, CifraConteudoEmail
├── Parametros/                       # Parametros (resolução Empresa → Sistema)
├── Seguranca/                        # UsuarioAtual (sem token → "sistema"; claims a partir da 003)
├── Observabilidade/                  # enrichers, filtro de dados sensíveis, Meter
└── DependencyInjection.cs

tests/Tarsys.Backoffice.UnitTests/            # Domain, handlers, assinatura HMAC, política de retentativa
tests/Tarsys.Backoffice.IntegrationTests/     # pipeline, outbox, trava, e-mail, parâmetros, logs
│   └── Infra/                                # fixture Postgres + Mailpit, receptor de webhook, command de exemplo
tests/Tarsys.Backoffice.ArchitectureTests/    # dependências entre projetos, fronteira de módulos, controllers finos
```

**Structure Decision**: estrutura do CRM ([padrão](<../../../../Tarsys CRM/crm-server/docs/padroes/estrutura-de-pastas.md>)) com pasta por módulo em Application, Domain e Persistence. Ao final da 001, `docs/padroes/README.md` recebe os nomes reais dos projetos e pastas (FR-028).

## Complexity Tracking

| Ponto | Por que é necessário | Alternativa mais simples recusada porque |
|---|---|---|
| Três contextos de banco com conexão e transação compartilhadas | Art. III: cada módulo só enxerga o próprio schema | Um contexto só deixaria qualquer handler acessar tabelas do outro módulo |
| Health checks e OpenAPI mapeados fora de controllers | São recursos de plataforma do ASP.NET Core, não endpoints de negócio; o Art. V trata de casos de uso | Controller para health só duplicaria o mecanismo nativo |

## Próximos passos

1. ~~Aprovar pacotes e asserções~~ — aprovados em 2026-11-26.
2. ~~Instalar o SDK do .NET 10~~ — ver Technical Context.
3. `/speckit-tasks` → `/speckit-analyze` → aprovação do G2.

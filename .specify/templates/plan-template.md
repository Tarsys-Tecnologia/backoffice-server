# Implementation Plan: [FEATURE]

**Branch**: `[###-feature-name]` | **Date**: [DATE] | **Spec**: [link]

**Input**: Feature specification from `/specs/[###-feature-name]/spec.md`

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

[Extract from feature spec: primary requirement + technical approach from research]

## Technical Context

<!--
  ACTION REQUIRED: Replace the content in this section with the technical details
  for the project. The structure here is presented in advisory capacity to guide
  the iteration process.
-->

**Language/Version**: C# / .NET 10 (LTS)

**Primary Dependencies**: ASP.NET Core (Controllers), ASP.NET Core Identity, OpenIddict, EF Core, FluentValidation, Serilog, OpenTelemetry [+ específicos da feature]

**Storage**: PostgreSQL (banco `tarsys_backoffice`, schema do módulo: [identidade/gestao/comum])

**Testing**: xUnit + AwesomeAssertions + NSubstitute + Testcontainers (Postgres); isolamento, contratos, arquitetura

**Target Platform**: Linux (Docker em VPS)

**Project Type**: web-service (API REST + servidor OpenID Connect; monólito modular Identidade/Gestao)

**Performance Goals**: [domain-specific, e.g., 1000 req/s, 10k lines/sec, 60 fps or NEEDS CLARIFICATION]

**Constraints**: [domain-specific, e.g., <200ms p95, <100MB memory, offline-capable or NEEDS CLARIFICATION]

**Scale/Scope**: [domain-specific, e.g., 10k users, 1M LOC, 50 screens or NEEDS CLARIFICATION]

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Marque cada artigo de `.specify/memory/constitution.md`. Toda exceção vai para *Complexity Tracking*.

- [ ] **Art. I** Núcleo genérico: nada por cliente ou segmento; `Segmento` nunca entra em regra
- [ ] **Art. II** Isolamento entre empresas: `EmpresaId` só da claim `tenant_id`, filtro global na área "Minha empresa", 404 entre empresas, API do staff com `[AdministrativeAccess]`, testes de isolamento planejados (inclusive Gerente fora das unidades dele)
- [ ] **Art. III** Dois módulos: Identidade e Gestao em schemas próprios, sem tabela nem FK cruzada; comunicação por contrato interno (`IGestaoConsulta`) ou evento interno
- [ ] **Art. IV** Configuração: regras de sessão e segurança como `ParametroDefinicao` com padrão que preserva o comportamento e faixa mín/máx; `auth.*` só pelo staff; nada de regra em `appsettings`
- [ ] **Art. V** Controllers finos + CQRS (sem Minimal APIs); `/connect/*` em passthrough com a regra em handlers
- [ ] **Art. VI** Test-first: toda task de código começa com teste falhando; fluxo de login com Testcontainers; teste próprio para cada regra de segurança
- [ ] **Art. VII** Contratos: OpenAPI em `contracts/`; claims, configuração e eventos em `docs/contratos/` atualizados no mesmo PR; CRM e Bot avisados; **fluxos para o front em `docs/front/` atualizados no nível de detalhe do artigo** (listar os arquivos)
- [ ] **Art. VIII** Migrações só aditivas (inclusive tabelas do Identity e do OpenIddict)
- [ ] **Art. IX** Nenhum NuGet novo sem aprovação (listar os pendentes); Identity e OpenIddict já aprovados
- [ ] **Art. X** Observabilidade: logs com EmpresaId/AcessoId/CorrelationId; códigos de erro do catálogo (`docs/contratos/erros.md`)
- [ ] **Art. XI** Segurança/LGPD: nada sensível em log ou texto claro; login não revela nada; registro de autenticação; auditoria por interceptor; suporte só com sessão de suporte; revogação imediata; 2FA dos cargos privilegiados; autorização por cargo e unidade
- [ ] **Art. XII** Gates G1–G7 previstos (ADR-0011 do CRM, via ADR-0012)

## Project Structure

### Documentation (this feature)

```text
specs/[###-feature]/
├── plan.md              # This file (/speckit-plan command output)
├── research.md          # Phase 0 output (/speckit-plan command)
├── data-model.md        # Phase 1 output (/speckit-plan command)
├── quickstart.md        # Phase 1 output (/speckit-plan command)
├── contracts/           # Phase 1 output (/speckit-plan command)
└── tasks.md             # Phase 2 output (/speckit-tasks command - NOT created by /speckit-plan)
```

### Source Code (repository root)
<!--
  ACTION REQUIRED: Replace the placeholder tree below with the concrete layout
  for this feature. Delete unused options and expand the chosen structure with
  real paths (e.g., apps/admin, packages/something). The delivered plan must
  not include Option labels.
-->

```text
# Estrutura do projeto: definida na feature 001 (fundação). Liste só os caminhos que esta feature cria ou altera.
src/Tarsys.Backoffice.Api/Controllers/<Modulo>/
src/Tarsys.Backoffice.Application/<Modulo>/Features/<Recurso>/<CasoDeUso>/
src/Tarsys.Backoffice.Domain/<Modulo>/<Agregado>/
src/Tarsys.Backoffice.Infrastructure/Persistence/Configurations/<Schema>/
tests/Tarsys.Backoffice.UnitTests/
tests/Tarsys.Backoffice.IntegrationTests/ (incl. Isolamento/ e Contratos/)
tests/Tarsys.Backoffice.ArchitectureTests/
```

**Structure Decision**: [Document the selected structure and reference the real
directories captured above]

## Complexity Tracking

> **Fill ONLY if Constitution Check has violations that must be justified**

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| [e.g., 4th project] | [current need] | [why 3 projects insufficient] |
| [e.g., Repository pattern] | [specific problem] | [why direct DB access insufficient] |

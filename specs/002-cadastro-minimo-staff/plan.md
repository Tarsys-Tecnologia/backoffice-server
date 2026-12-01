# Implementation Plan: Cadastro mínimo do staff

**Branch**: `002-cadastro-minimo-staff` | **Date**: 2026-12-01 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/002-cadastro-minimo-staff/spec.md` (aprovada no G1 em 2026-12-01)

**Status**: Plano e tasks aprovados no G2 em 2026-12-01 (Lucas: "Pode continuar")

## Summary

Cadastro do staff no módulo Gestao: `Empresa` (agregado com `Unidade`s), `Licenca` com máquina de estados, catálogo `ProdutoTarsys` e a empresa `TARSYS` em seed, expostos por uma API administrativa (`/api/v1/empresas`, `/licencas`, `/produtos`) com Controllers + CQRS sobre a fundação da 001. Acesso por chave provisória do staff só em Development, Testes e Staging (401 em Production até a 003). Unicidade do código e da licença vigente garantidas pelo banco, com a violação traduzida para o código do catálogo. Homologação online no Render gratuito (Dockerfile, Postgres, CORS) para o front do painel. Decisões em [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10 (SDK 10.0.404, `global.json`).

**Primary Dependencies**: as da 001. **Nenhum pacote novo** (autenticação, autorização e CORS são do ASP.NET Core; `xmin` e o erro `23505` são do Npgsql).

**Storage**: PostgreSQL, schema `gestao` (`Empresa`, `Unidade`, `ProdutoTarsys`, `Licenca`) — [data-model.md](data-model.md). Migração nova, só aditiva.

**Testing**: xUnit v3 + AwesomeAssertions + NSubstitute + Testcontainers, como na 001.

**Target Platform**: Linux (Docker). Homologação no Render (ADR-0013); produção na VPS (depois).

**Project Type**: web-service (API administrativa).

**Performance Goals**: listagem paginada em até 20 itens por página por padrão; sem meta além disso (dezenas de empresas no início).

**Constraints**: chave provisória nunca aceita em Production; nenhum dado real de cliente em Staging; código da empresa imutável.

**Scale/Scope**: uma empresa no piloto; dezenas no primeiro ano.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.* Resultado: **passa**, antes e depois do desenho.

- [x] **Art. I** Núcleo genérico: `Segmento` só para relatório; nada por cliente.
- [x] **Art. II** Isolamento: a API é do staff, marcada `[AdministrativeAccess]` (sem filtro por empresa, toda ação auditada); teste de arquitetura exige o atributo em todo controller do staff; teste de que Production responde 401. Endpoints do cliente (com filtro por `tenant_id`) só na 005.
- [x] **Art. III** Dois módulos: tudo no Gestao; o primeiro Administrador saiu da 002 justamente para não cruzar com o Identidade (FR-013).
- [x] **Art. IV** Configuração: nenhuma regra nova em `appsettings`; limites comerciais ficam para os planos (FR-019).
- [x] **Art. V** Controllers finos + CQRS: um command/query por endpoint; a tradução de violação de unicidade fica na `UnidadeDeTrabalho`, não no controller.
- [x] **Art. VI** Test-first: domínio, handlers, autenticação provisória, concorrência e corrida do código duplicado com teste antes do código.
- [x] **Art. VII** Contratos: [contracts/staff-api.openapi.yaml](contracts/staff-api.openapi.yaml); nenhum evento novo (provisionamento é da 004); **fluxos para o front** novos: `docs/front/10-staff-empresas.md`, `11-staff-unidades.md`, `12-staff-licencas.md`, e `00-referencia-comum.md` alterado (chave provisória, URL de homologação).
- [x] **Art. VIII** Migrações só aditivas (tabelas, índices e seed novos).
- [x] **Art. IX** Nenhum pacote novo.
- [x] **Art. X** Observabilidade: logs com `CorrelationId`; o documento e o contato nunca no log.
- [x] **Art. XI** Segurança: chave provisória em secret, comparada em tempo constante, mínimo de 32 caracteres, inexistente em Production; Staging só HTTPS e sem dado real; auditoria de tudo.
- [x] **Art. XII** Gates: G1 aprovado; G2 = este plano + tasks + analyze.

Mudança na fundação (registrada em research R2): `IUnidadeDeTrabalho.ConfirmarAsync` passa a devolver `Error?` para traduzir violação de unicidade em código do catálogo.

## Project Structure

### Documentation (this feature)

```text
specs/002-cadastro-minimo-staff/
├── spec.md · plan.md · research.md · data-model.md · quickstart.md
├── contracts/staff-api.openapi.yaml
├── checklists/requirements.md
└── tasks.md              # /speckit-tasks
```

### Source Code (repository root)

```text
Dockerfile · .dockerignore                                    # US6
src/Tarsys.Backoffice.Domain/Gestao/Empresas/                 # Empresa, Unidade, Codigo, Documento, FusoHorario
src/Tarsys.Backoffice.Domain/Gestao/Licencas/                 # Licenca, StatusLicenca, ProdutoTarsys
src/Tarsys.Backoffice.Application/Gestao/Empresas/            # portas (IEmpresaRepositorio, ILicencaRepositorio)
src/Tarsys.Backoffice.Application/Gestao/Features/Empresas/{CriarEmpresa,EditarEmpresa,ListarEmpresas,ObterEmpresa}/
src/Tarsys.Backoffice.Application/Gestao/Features/Unidades/{IncluirUnidade,RenomearUnidade,DesativarUnidade,ReativarUnidade}/
src/Tarsys.Backoffice.Application/Gestao/Features/Licencas/{RegistrarLicenca,EditarLicenca,MudarStatusLicenca}/
src/Tarsys.Backoffice.Application/Gestao/Features/Produtos/ListarProdutos/
src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/{Configurations,Migrations}/   # mapeamentos, seed, migração
src/Tarsys.Backoffice.Infrastructure/Persistence/Conexao/     # tradução de violação de unicidade
src/Tarsys.Backoffice.Api/Controllers/Gestao/                 # StaffEmpresasController, StaffLicencasController, StaffProdutosController
src/Tarsys.Backoffice.Api/Seguranca/                          # ChaveStaffHandler, AdministrativeAccessAttribute, UsuarioDoRequest, CORS
tests/... UnitTests (Domain/Gestao, Application/Gestao), IntegrationTests (Gestao/, Seguranca/), ArchitectureTests
docs/front/10-staff-empresas.md · 11-staff-unidades.md · 12-staff-licencas.md · 00-referencia-comum.md
```

**Structure Decision**: a da 001 (docs/padroes/README.md), com a pasta `Seguranca/` nova na API.

## Complexity Tracking

| Ponto | Por que é necessário | Alternativa mais simples recusada porque |
|---|---|---|
| Tradução de violação de unicidade na `UnidadeDeTrabalho` | A corrida do código duplicado só é resolvida pelo índice; sem tradução vira 500 | Checar antes de gravar não fecha a corrida (SC-002) |
| Esquema de autenticação provisório | Não há login até a 003 e o front precisa testar | Deixar a API aberta em dev/staging violaria o Art. XI |

## Próximos passos

1. `/speckit-tasks` → `/speckit-analyze` → G2.
2. Workspace do Render criado pelo Lucas (para a US6).

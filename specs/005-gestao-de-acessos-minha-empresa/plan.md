# Implementation Plan: Gestão de acessos ("Minha empresa")

**Branch**: `005-gestao-de-acessos-minha-empresa` | **Date**: 2026-12-06 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/005-gestao-de-acessos-minha-empresa/spec.md` (aprovada no G1 em 2026-12-06, Q1 B, Q2–Q4 A)

**Status**: G2 aprovado em 2026-12-06 (Lucas: "G2 aprovado"). Nenhum pacote novo. Nenhuma migração.

## Summary

Dá ao Administrador e ao Gerente de cada empresa a gestão dos próprios acessos, pela API da área "Minha empresa":

- **Rotas novas** (`/api/v1/empresa`, `/api/v1/acessos*`), só com o token do `conta-web` (escopo `backoffice.acessos`), política `MinhaEmpresa`; a empresa vem do token.
- **Mesmos casos de uso do staff** (criar, alterar, desativar, reativar, senha provisória, reenviar convite), agora com um **ator** (`Staff`, `Administrador`, `Gerente`) e uma `PoliticaAcessos` que decide quem pode o quê (R1). Revogação, `AcessoRevogado` e auditoria continuam como na 003/004.
- **Gerente:** só vê colaboradores com unidade dele (404 fora disso), só cria `Colaborador` nas unidades dele, mexe só nas unidades dele ao alterar, libera produtos licenciados (Q3), vê o e-mail completo (Q2).
- **Ninguém mexe no próprio acesso** pela área (Q4, 403).
- **Lista paginada** com filtro do Gerente no SQL (R3) e `GET /empresa` com `vagasUsadas` e `vagasTotal = null` (R7).
- **Chave do staff** sem mudança (Q1); só o texto dos fluxos.

Decisões em [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10 (SDK 10.0.404).

**Primary Dependencies**: as da 001–004 (EF Core + Npgsql, OpenIddict 7.10.0, FluentValidation, Scalar.AspNetCore). **Nenhum pacote novo.**

**Storage**: PostgreSQL, **sem mudança de esquema** ([data-model.md](data-model.md)).

**Testing**: xUnit v3 + AwesomeAssertions + NSubstitute + Testcontainers (Postgres + Mailpit). Tokens do `conta-web` pelo `ClienteOidc` da 003. `ReceptorWebhookFalso` da 004 para o `AcessoRevogado`.

**Target Platform**: Linux (Docker). Homologação no Render (ADR-0013).

**Project Type**: web-service.

**Performance Goals**: lista de até 100 itens abaixo de 100 ms no servidor, com o filtro do Gerente no SQL (índice que já existe em `AcessoUnidade`).

**Constraints**:
- Toda leitura e escrita do cliente filtrada pela empresa do token.
- Fora do alcance = 404 (não revela que o acesso existe).
- O alcance do ator vem do banco a cada pedido (FR-003).

**Scale/Scope**: piloto com uma empresa, poucas unidades e dezenas de acessos.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.* Resultado: **passa**, antes e depois do desenho.

- [x] **Art. I** Núcleo genérico: as regras por cargo são as mesmas para todas as empresas; nada por cliente.
- [x] **Art. II** Isolamento: empresa só do token (FR-002), Gerente filtrado por unidade no SQL (R3), 404 fora do alcance, teste por rota e por ator (FR-020).
- [x] **Art. III** Módulos: tudo na Identidade; a Gestao só é lida pela `IGestaoConsulta` da 003. Nenhuma porta nova entre módulos.
- [x] **Art. IV** Configuração: nenhum parâmetro novo; o cliente `conta-web` já existe na configuração do OIDC.
- [x] **Art. V** Controllers finos + CQRS: `MinhaEmpresaAcessosController` e `MinhaEmpresaController`, um command ou query por endpoint, os mesmos handlers do staff com o ator.
- [x] **Art. VI** Test-first: `PoliticaAcessos` em unitário; cada rota com integração e isolamento antes do código; "Pronto quando" automatizado.
- [x] **Art. VII** Contratos:
  - novo: [minha-empresa-api](contracts/minha-empresa-api.openapi.yaml), conferido contra o OpenAPI gerado;
  - nada muda em `docs/contratos/` (token e eventos iguais);
  - fluxos para o front: `09` fechado; `00`, `04`, `05`, `10`, `13`, `14` e `README` ajustados.
- [x] **Art. VIII** Sem migração.
- [x] **Art. IX** Sem pacote novo.
- [x] **Art. X** Observabilidade: registro do caso de uso e auditoria com o ator, como no staff; nenhuma métrica nova.
- [x] **Art. XI** Segurança:
  - token só do `conta-web` com o escopo certo (R2);
  - cargo e unidades relidos do banco (R1);
  - nenhuma ação no próprio acesso (Q4);
  - senha provisória com `no-store`;
  - e-mail completo só para quem já vê o acesso (Q2).
- [x] **Art. XII** Gates: G1 aprovado; G2 = este plano + tasks + analyze.

Mudanças na fundação:
- Commands e queries de acessos ganham o parâmetro `AtorAcessos` (as rotas do staff passam `Staff`, comportamento igual).
- Teste de arquitetura de autorização aceita a política `MinhaEmpresa`.

## Project Structure

### Documentation (this feature)

```text
specs/005-gestao-de-acessos-minha-empresa/
├── spec.md · plan.md · research.md · data-model.md · quickstart.md
├── contracts/minha-empresa-api.openapi.yaml
├── checklists/requirements.md
└── tasks.md              # /speckit-tasks
```

### Source Code (repository root)

```text
src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/AtorAcessos.cs        # ator + ResolverAtor (R1)
src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/PoliticaAcessos.cs    # regras por ator (R1, R4, R6)
src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/Acessos.cs           # commands com o ator
src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/ConsultasAcessos.cs  # ListarPagina, ObterEmpresaDoAtor (R3, R7)
src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/ConsultasAcessos.cs    # projeções
src/Tarsys.Backoffice.Api/Seguranca/MinhaEmpresa.cs                                 # política (R2)
src/Tarsys.Backoffice.Api/Controllers/Identidade/MinhaEmpresaAcessosController.cs  # /api/v1/acessos*
src/Tarsys.Backoffice.Api/Controllers/Identidade/MinhaEmpresaController.cs         # /api/v1/empresa
src/Tarsys.Backoffice.Api/Controllers/Identidade/StaffAcessosController.cs         # passa AtorAcessos.Staff
tests/... UnitTests/Application/Identidade/PoliticaAcessosTests.cs
          IntegrationTests/MinhaEmpresa/ (rotas, isolamento, pronto quando, contrato)
          ArchitectureTests/AcessoAdministrativoTests.cs
docs/front/09 (fechado) · 00 · 04 · 05 · 10 · 13 · 14 · README
```

**Structure Decision**: a da 001–004 (`docs/padroes/README.md`). Pasta nova de testes `IntegrationTests/MinhaEmpresa/`, para separar da API do staff.

## Complexity Tracking

| Ponto | Por que é necessário | Alternativa mais simples recusada porque |
|---|---|---|
| Ator nos commands de acessos | Um caso de uso para staff e cliente (FR-011), regras num lugar só | Handlers separados duplicariam revogação, último Administrador e eventos |
| Ator relido do banco a cada pedido | Rebaixamento ou unidade tirada valem na hora (FR-003) | Só as claims deixariam até 10 min de poder antigo |

## Riscos

- **Regressão na API do staff** ao pôr o ator nos handlers: mitigado pelos testes da 003/004 (SC-004) e pelo `Staff` manter o caminho de hoje.
- **Vazamento entre unidades** num filtro esquecido: mitigado pela tabela de isolamento por rota e por ator (FR-020) e pelo 404 uniforme.
- **Sem front para testar à mão:** a prova é automática (token do `conta-web` pelo `ClienteOidc`); o teste manual espera o front da "Minha empresa".

## Próximos passos

1. `/speckit-tasks` → `/speckit-analyze` → G2.
2. Na homologação, quando houver o front: variáveis do `conta-web` no Render (o Lucas aplica; eu só oriento).

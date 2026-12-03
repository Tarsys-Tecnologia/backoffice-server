# Implementation Plan: Contrato com os produtos

**Branch**: `004-contrato-com-produtos` | **Date**: 2026-12-03 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/004-contrato-com-produtos/spec.md` (aprovada no G1 em 2026-12-03, Q1–Q4 opção A)

**Status**: Plano e tasks aprovados no G2 em 2026-12-03 (Lucas: "G2 aprovado"). Nenhum pacote novo.

## Summary

Fecha o contrato do Backoffice com o CRM e o Bot:

- **Configuração**: `GET /api/v1/tenants/{tenantId}/configuracao?produto=` para os serviços `crm-api` e `bot-api` (token de serviço da 003), montada por projeção, com `ETag` por hash do conteúdo e 304.
- **Eventos na outbox da 001**, gravados na transação de cada command:
  - `TenantProvisionado` v2 ao registrar a licença, e pelo "reenviar provisionamento" do staff;
  - `ConfiguracaoTenantAlterada` v1 em toda mudança de empresa, unidade, licença ou parâmetro de produto;
  - `AcessoRevogado` v1 dentro da revogação que a 003 já faz, com `revogadoEm` truncado.
- **Empresa**: desativar e reativar; desativar derruba todas as sessões e não deixa cadastrar nela.
- **Módulos**: catálogo fixo por produto, todos ligados.
- **Staff**: lista do que falhou e reenvio.
- **Testes**: de contrato contra os JSON Schemas, com validador mínimo próprio, e o "Pronto quando" de ponta a ponta.

Decisões em [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10 (SDK 10.0.404).

**Primary Dependencies**: as da 001–003 (EF Core + Npgsql 10.0.4, OpenIddict 7.10.0, FluentValidation). **Nenhum pacote novo** (validador de schema próprio nos testes, research R11).

**Storage**: PostgreSQL. Tabela nova `gestao.Modulo` com seed. Resto sem mudança de esquema: `Empresa`, `OutboxMensagem` e `Auditoria` só ganham comportamento ([data-model.md](data-model.md)). Migração `AdicionarModulosProduto`, só aditiva.

**Testing**: xUnit v3 + AwesomeAssertions + NSubstitute + Testcontainers (Postgres + Mailpit). `FakeTimeProvider` para `revogadoEm`. `ReceptorWebhookFalso` da 001 com dois destinos (`CRM`, `TARSYSBOT`). Validação de JWT pelo JWKS como na 003.

**Target Platform**: Linux (Docker). Homologação no Render (ADR-0013).

**Project Type**: web-service.

**Performance Goals**:
- Configuração abaixo de 100 ms no servidor, com poucas linhas por empresa.
- `AcessoRevogado` entregue em até 1 min (intervalo do worker, SC-002).

**Constraints**:
- Evento só com a transação confirmada.
- Nenhum dado pessoal nos eventos.
- A lista de falhas não traz corpo nem conteúdo.
- Um serviço nunca lê o produto do outro.

**Scale/Scope**: piloto com uma empresa e dois produtos; dezenas de eventos por dia.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.* Resultado: **passa**, antes e depois do desenho.

- [x] **Art. I** Núcleo genérico: catálogo de módulos e regras de evento iguais para todas as empresas; nada por cliente.
- [x] **Art. II** Isolamento: cada evento e cada configuração carrega uma empresa só; o token de serviço não tem empresa e é limitado ao produto do cliente (R4); a API do staff segue `[AdministrativeAccess]` e auditada.
- [x] **Art. III** Dois módulos: a desativação da empresa (Gestao) derruba sessões pela porta `ISessoesDaEmpresa` em `Application/Contratos`, implementada na Infrastructure (R8), no mesmo padrão da `IGestaoConsulta` da 003. O teste de fronteira passa a permitir também essa interface.
- [x] **Art. IV** Configuração: destinos em configuração de operação (R1); nenhum parâmetro novo.
- [x] **Art. V** Controllers finos + CQRS: um command ou query por endpoint (configuração, desativar/reativar, provisionar, listar falhas, reenviar um, reenviar destino).
- [x] **Art. VI** Test-first: cada FR com teste antes; "Pronto quando" automatizado (FR-021).
- [x] **Art. VII** Contratos:
  - novos: [configuracao-api](contracts/configuracao-api.openapi.yaml) e [staff-produtos-api](contracts/staff-produtos-api.openapi.yaml);
  - eventos e configuração validados contra `docs/contratos/` (só a descrição de `limites` muda);
  - fluxos para o front: `07`, `10`, `12` e `13` alterados, `14` novo;
  - aviso ao CRM e ao Bot (FR-022).
- [x] **Art. VIII** Migração só aditiva (`AdicionarModulosProduto`), com SQL idempotente para a homologação.
- [x] **Art. IX** Sem pacote novo. `JsonSchema.Net` 9.x foi descartado por licença (R11).
- [x] **Art. X** Observabilidade:
  - log de cada evento gravado (tipo, destino, `EmpresaId`, sem corpo);
  - métrica de `Falhou` da 001;
  - registro de autenticação com motivo `EmpresaDesativada`.
- [x] **Art. XI** Segurança:
  - segredos dos destinos só em ambiente;
  - eventos só com ids;
  - reenvio e reprovisionamento auditados;
  - empresa desativada derruba sessões na mesma transação.
- [x] **Art. XII** Gates: G1 aprovado; G2 = este plano + tasks + analyze.

Mudanças na fundação:
- `IRevogacaoSessoes` recebe um `Revogacao` (com motivo tipado e produtos a avisar), em vez de motivo texto (R6).
- Porta nova `IAuditoria` para registros explícitos (R10).
- Teste de arquitetura de autorização aceita a política `ServicoConfiguracao` (R4).

## Project Structure

### Documentation (this feature)

```text
specs/004-contrato-com-produtos/
├── spec.md · plan.md · research.md · data-model.md · quickstart.md
├── contracts/configuracao-api.openapi.yaml · staff-produtos-api.openapi.yaml
├── checklists/requirements.md
├── tasks.md              # /speckit-tasks
├── aviso-crm-bot.md      # FR-022 (implementação)
└── sql/gestao.sql        # SQL idempotente da migração (implementação)
```

### Source Code (repository root)

```text
src/Tarsys.Backoffice.Domain/Gestao/Empresas/Empresa.cs              # Desativar, Reativar, guarda de unidade
src/Tarsys.Backoffice.Domain/Gestao/Licencas/Modulo.cs               # catálogo (novo)
src/Tarsys.Backoffice.Application/Abstractions/                      # IAuditoria, IOutboxAdministracao
src/Tarsys.Backoffice.Application/Contratos/ISessoesDaEmpresa.cs     # porta entre módulos (R8)
src/Tarsys.Backoffice.Application/Gestao/Produtos/AvisosProdutos.cs  # TenantProvisionado, ConfiguracaoTenantAlterada (R2)
src/Tarsys.Backoffice.Application/Gestao/Features/Configuracao/      # ObterConfiguracaoQuery (R3)
src/Tarsys.Backoffice.Application/Gestao/Features/Empresas/MudarSituacaoEmpresa/
src/Tarsys.Backoffice.Application/Gestao/Features/Licencas/          # + ReprovisionarProduto; eventos no registrar/editar/mudar status
src/Tarsys.Backoffice.Application/Gestao/Features/Empresas/          # eventos em editar empresa e unidades
src/Tarsys.Backoffice.Application/Gestao/Features/Parametros/        # evento em DefinirValorParametro (R12)
src/Tarsys.Backoffice.Application/Identidade/Portas.cs               # Revogacao, MotivoRevogacao (R6)
src/Tarsys.Backoffice.Application/Outbox/                            # ListarFalhas, Reenviar, ReenviarDestino
src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/             # Modulo config + migração, consulta da configuração
src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/         # RevogacaoSessoes (+AcessoRevogado), SessoesDaEmpresa
src/Tarsys.Backoffice.Infrastructure/Outbox/OutboxAdministracao.cs
src/Tarsys.Backoffice.Infrastructure/Persistence/Comum/Auditoria.cs  # IAuditoria
src/Tarsys.Backoffice.Api/Controllers/Integracao/ConfiguracaoController.cs
src/Tarsys.Backoffice.Api/Controllers/Gestao/                        # desativar/reativar, provisionar
src/Tarsys.Backoffice.Api/Controllers/Comum/StaffOutboxController.cs
src/Tarsys.Backoffice.Api/Seguranca/ServicoConfiguracao.cs           # política (R4)
tests/... UnitTests (Domain/Gestao, Application/Gestao, Application/Identidade),
          IntegrationTests (Produtos/, Contratos/, Outbox/, Gestao/), ArchitectureTests
docs/front/07 · 10 · 12 · 13 (alterados) · 14-staff-entregas-com-falha.md (novo) · README
docs/contratos/configuracao.v1.schema.json (descrição de limites) · eventos/README.md · docs/padroes/README.md
```

**Structure Decision**: a da 001–003 (`docs/padroes/README.md`). Pasta nova `Application/Outbox/`: o reenvio é do módulo comum, não de Gestao nem de Identidade. Pasta nova `Controllers/Integracao/`: o que os serviços dos produtos consomem.

## Complexity Tracking

| Ponto | Por que é necessário | Alternativa mais simples recusada porque |
|---|---|---|
| Validador de JSON Schema próprio nos testes | Testes de contrato do corpo real (FR-020) sem pacote novo | `JsonSchema.Net` 9.x não é mais MIT; validar só exemplos não testa o código |
| Porta `ISessoesDaEmpresa` entre módulos | Gestao derruba sessões da Identidade sem depender dela (Art. III) | Chamada direta violaria a fronteira |
| ETag por hash do conteúdo | Muda exatamente quando o conteúdo muda, sem coluna de versão em várias tabelas | Contador por empresa exigiria tocar todo command |

## Próximos passos

1. `/speckit-tasks` → `/speckit-analyze` → G2.
2. Na implementação: variáveis `Outbox__Destinos__CRM__*` e `__TARSYSBOT__*` no Render quando os receptores existirem (o Lucas aplica; eu só oriento).

# Quickstart: Contrato com os produtos

Guia para validar a feature de ponta a ponta. Contratos: [configuracao-api](contracts/configuracao-api.openapi.yaml), [staff-produtos-api](contracts/staff-produtos-api.openapi.yaml), eventos em [`docs/contratos/eventos/`](../../docs/contratos/eventos/README.md). Dados: [data-model.md](data-model.md).

## Pré-requisitos

- Docker Desktop rodando (Testcontainers: Postgres 18 e Mailpit).
- .NET SDK 10.0.404.

## Testes automatizados

```powershell
dotnet build -warnaserror
dotnet test
dotnet format --verify-no-changes
```

Esperado: suíte verde, incluindo:

- `Contratos/ContratoProdutosTests`: rotas novas iguais aos dois contratos OpenAPI; corpos reais da configuração e dos três eventos válidos pelos schemas.
- `Produtos/ProntoQuandoTests` (FR-021): receptor no formato do CRM recebe `TenantProvisionado` v2 → lê a configuração com o token do `crm-api` → recebe `AcessoRevogado` ao desativar o acesso → o validador de referência recusa o token com `iat < revogadoEm` e aceita um token novo.

## Roteiro manual (local ou homologação)

1. Configure os destinos: `Outbox__Destinos__CRM__Url`, `Outbox__Destinos__CRM__Segredo`, idem `TARSYSBOT` (um receptor de teste, ex.: o do `cenario.mjs` da 003 ou um `webhook.site` só na homologação, nunca com dados reais).
2. Staff registra uma licença `Trial` do CRM para uma empresa → o receptor recebe `TenantProvisionado` v2 assinado.
3. `POST /connect/token` (`client_credentials`, `crm-api`, `scope=backoffice.configuracao`) → `GET /api/v1/tenants/{id}/configuracao?produto=CRM` → 200 com `ETag`; repetir com `If-None-Match` → 304; com `produto=TARSYSBOT` → 403.
4. Staff renomeia uma unidade → `ConfiguracaoTenantAlterada` para o CRM; a configuração devolve outro `ETag`.
5. Colaborador entra no CRM; staff o desativa → `AcessoRevogado` (`motivo = Desativado`, `revogadoEm` sem fração).
6. Staff desativa a empresa → `ConfiguracaoTenantAlterada`, configuração com `empresa.ativa = false`, renovação recusada; reativa → entra de novo.
7. Receptor devolvendo 400 → evento vai a `Falhou`; `GET /api/v1/outbox/falhas` mostra; corrige o receptor; `POST /api/v1/outbox/{id}/reenviar` → `Entregue` com o mesmo `eventId`.
8. Empresa do piloto já cadastrada antes desta feature: `POST /api/v1/empresas/{id}/produtos/CRM/provisionar` → 202.

## Homologação (Render)

- Variáveis novas: `Outbox__Destinos__CRM__*` e `Outbox__Destinos__TARSYSBOT__*` (URL do receptor do produto quando existir). Sem destino, os eventos ficam `Pendente` com aviso no log e saem quando o destino for configurado.
- Migração `AdicionarModulosProduto` (SQL idempotente em `sql/gestao.sql`, como na 003).

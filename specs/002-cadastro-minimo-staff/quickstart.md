# Quickstart: Cadastro mínimo do staff (002)

Pré-requisitos e ambiente local: os da [001](../001-fundacao/quickstart.md) (SDK 10.0.404, Docker, `docker compose up -d`, connection string em User Secrets).

## Chave provisória do staff (Development)

```powershell
dotnet user-secrets set "Staff:ChaveProvisoria" "<uma chave aleatória com 32+ caracteres>" --project src/Tarsys.Backoffice.Api
```

Todas as chamadas abaixo levam o header `X-Chave-Staff: <a chave>`.

## Cenário do "Pronto quando" (SC-001)

1. `GET /api/v1/produtos` → 200 com `BACKOFFICE`, `CRM`, `TARSYSBOT`.
2. `POST /api/v1/empresas` com código, nome, fuso e as lojas do piloto em `unidades` → 201 com `id`.
3. Repetir o `POST` com o mesmo código em minúsculas → 409 `CODIGO_EMPRESA_DUPLICADO`.
4. `POST /api/v1/empresas/{id}/licencas` com `produto: "CRM"`, `status: "Trial"` → 201; idem `TARSYSBOT`.
5. `GET /api/v1/empresas/{id}` → empresa com as unidades e as duas licenças `Trial`.
6. `POST /api/v1/licencas/{id}/suspender`, depois `reativar` → 204; `ativar` numa `Ativa` → 409 `CONFLITO`.
7. Sem o header, ou com a chave errada → 401 `NAO_AUTORIZADO`.
8. No banco: `comum."Auditoria"` tem as linhas `Gestao.Empresa`, `Gestao.Unidade` e `Gestao.Licenca`.

## Homologação (US6)

Depois que o workspace do Render existir (Lucas):

| # | Verificação | Esperado |
|---|---|---|
| 1 | `GET https://<servico>.onrender.com/health/ready` | 200 (a primeira chamada pode levar ~1 min se o serviço estava dormindo) |
| 2 | Cenário acima contra a URL do Render, com a chave de Staging | Igual ao local |
| 3 | `POST` sem a chave | 401 |
| 4 | Chamada do navegador a partir da origem do front de homologação | CORS liberado só para ela |

## Testes automatizados

```powershell
dotnet test --solution Tarsys.Backoffice.sln
```

Cobrem: regras do domínio (código, documento, fuso, unidades, transições de licença), handlers, isolamento do staff (Production → 401), código duplicado em requisições simultâneas, concorrência otimista, auditoria e o contrato da API contra `contracts/staff-api.openapi.yaml`.

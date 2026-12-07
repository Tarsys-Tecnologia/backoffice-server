# Quickstart: validar a 006

## Automático

```powershell
dotnet build -warnaserror
dotnet format --verify-no-changes
dotnet test
```

Os testes que provam a feature (nomes em [tasks.md](tasks.md)):

- **"Pronto quando" (FR-024):** o staff entra no `backoffice-web` com o código do e-mail, abre a sessão de suporte para a empresa do piloto no `TARSYSBOT`, o `bot-web` faz o authorize com `suporte_sessao_id` no mesmo navegador, e o token, validado só com o JWKS, traz `tenant_id` da empresa e `act` do staff. Com o relógio de teste depois do prazo: a renovação dá `invalid_grant`, um novo authorize com o mesmo id dá `access_denied` e a sessão aparece `Expirada`.
- **Recusas (FR-025):** outro staff, cliente comum, outro produto, sessão vencida ou encerrada, empresa desativada, licença cancelada e `backoffice-web`/`conta-web` → `access_denied`, sem token.
- **Encerramento (FR-014, FR-015):** encerrar antes do prazo (e desativar o staff) → `AcessoRevogado` com `SuporteEncerrado` no receptor de teste e renovação recusada.
- **Contrato (FR-022, FR-023):** rotas de [`contracts/suporte-api.openapi.yaml`](contracts/suporte-api.openapi.yaml) contra o OpenAPI gerado; `AcessoRevogado.v1` e o token de suporte contra `docs/contratos/`.
- **Sem regressão (SC-005):** os testes da 003, 004 e 005 continuam verdes.

## Manual, na homologação

Depende do front de um produto com a rota de entrada de suporte (Q5). Até lá, a prova é a automática. Com o front do Bot:

1. No Render (o Lucas aplica; eu só oriento): `Suporte__UrlEntrada__TARSYSBOT = https://<front do bot>/<rota combinada>?sessao={id}` ([doc do Render](../../docs/processo/homologacao-render.md)).
2. O staff entra no painel (ou pelo Scalar com o token do `backoffice-web`) e chama `POST /api/v1/suporte/sessoes` com a empresa do piloto, `TARSYSBOT` e o motivo.
3. Abrir a `urlEntrada` da resposta no mesmo navegador: o Bot entra sem pedir senha, com a faixa "Modo suporte Tarsys — <nome>".
4. `POST /api/v1/suporte/sessoes/{id}/encerrar` e conferir que o Bot recebeu o `AcessoRevogado` e deixou de aceitar o token.
5. Conferir a sessão em `GET /api/v1/suporte/sessoes?empresaId=...` e as linhas de `identidade."RegistroAutenticacao"` com o `SessaoSuporteId`.

# Contrato OIDC da 003

Complementa `docs/contratos/token.md` (que é a fonte para os produtos e é fechado nesta feature). Endpoints do OpenIddict; erros no formato OAuth (`error`, `error_description`), não ProblemDetails.

| Endpoint | Método | Uso | Observação |
|---|---|---|---|
| `/.well-known/openid-configuration` | GET | Descoberta | `issuer` = `Oidc:Emissor` do ambiente |
| `/.well-known/jwks` | GET | Chaves públicas | Todas as chaves de assinatura configuradas (rotação) |
| `/connect/authorize` | GET | Code + PKCE (`S256` obrigatório) | Sem sessão concluída → 302 para `Login:UrlFront?retorno=<authorize>`; recusas → `error=access_denied` no `redirect_uri` |
| `/connect/token` | POST | `authorization_code`, `refresh_token`, `client_credentials` | CORS só das origens do cliente; limite por IP; refresh recusado → `invalid_grant` |
| `/connect/logout` | GET/POST | End session (`id_token_hint`, `post_logout_redirect_uri`) | Encerra a sessão de login e revoga as autorizações de todos os produtos dela |
| `/connect/revoke` | POST | Revoga refresh token | CORS como o token |

## Clientes (configuração por ambiente: `Oidc:Clientes:<id>`)

| Cliente | Tipo | Grant | `aud` | Escopos | Quem pode |
|---|---|---|---|---|---|
| `crm-web` | público | code + refresh | `CRM` | `openid crm offline_access` | Acesso com `CRM` liberado e licença não cancelada |
| `bot-web` | público | code + refresh | `TARSYSBOT` | `openid bot offline_access` | Acesso com `TARSYSBOT` liberado e licença não cancelada |
| `backoffice-web` | público | code + refresh | `BACKOFFICE` | `openid backoffice offline_access` | Só `StaffTarsys` |
| `conta-web` | público | code + refresh | `BACKOFFICE` | `openid backoffice.acessos offline_access` | Administrador e Gerente (a API dele é da 005) |
| `crm-api`, `bot-api` | confidencial | client credentials | `BACKOFFICE` | `backoffice.configuracao` | Segredo por secret de ambiente |

## Validades

- Access token: `auth.tokenAcesso.minutos`.
- Refresh token: deslizante = ocioso do cargo; absoluto = máximo do cargo, conferido no token passthrough pela `SessaoLogin` (research R5).
- Código de autorização: 5 min (padrão do OpenIddict).

## Claims

Exatamente as de `docs/contratos/token.md` (`amr` = `["pwd"]` ou `["pwd","otp"]`; sem `act` até a 006). Token de client credentials: `sub` = id do cliente, `aud = BACKOFFICE`, escopo `backoffice.configuracao`, sem `tenant_id`.

# Contrato do token (login único)

Decisões: [ADR-0002](../adr/0002-login-unico-com-identity-e-openiddict.md), [ADR-0003](../adr/0003-tela-de-login-separada-no-host-do-emissor.md), [ADR-0004](../adr/0004-token-curto-e-evento-acesso-revogado.md), [ADR-0005](../adr/0005-login-por-codigo-da-empresa-e-pessoa-separada-de-acesso.md), [ADR-0009](../adr/0009-client-credentials-entre-servicos.md), [ADR-0011](../adr/0011-modo-suporte-do-staff-com-claim-act.md). Contexto: [visão §7.4 a §7.6](../produto/visao-e-arquitetura.md).

Este documento é o que o CRM, o Bot e os fronts podem assumir sobre o token. Mudança incompatível exige claim nova sem remover a antiga (Art. VII).

## Emissor e chaves

| Item | Valor |
|---|---|
| Emissor (`iss`) | `https://login.tarsys.com.br` (em desenvolvimento, `https://localhost:<porta>`) |
| Descoberta | `/.well-known/openid-configuration` |
| Chaves públicas | `/.well-known/jwks` |
| Formato do access token | JWT assinado (RS256), **não criptografado** |
| Validade do access token | `auth.tokenAcesso.minutos`, padrão 10 (5–15) |

Rotação de chave **[Definido na 003]**: o Backoffice aceita mais de um certificado de assinatura (`Oidc__Certificados__Assinatura__0`, `__1`...); todos aparecem no JWKS e assina o que vence por último (regra do OpenIddict). Para trocar: acrescente o novo, espere os tokens antigos vencerem (10 min) e retire o antigo. O produto busca o JWKS de novo quando recebe um `kid` desconhecido.

## Claims do access token

| Claim | Tipo | Sempre | Valor |
|---|---|---|---|
| `iss`, `iat`, `exp`, `jti` | padrão | sim | `iat` e `exp` em segundos inteiros |
| `aud` | string | sim | código do produto no catálogo (`CRM`, `TARSYSBOT`, `AGRO`…) para o token do front do produto, ou `BACKOFFICE` para o painel e a área "Minha empresa". É o `Produto` configurado no cliente OIDC, não uma lista fixa; produto novo não muda este contrato **[Definido na 010]** |
| `sub` | uuid | sim | `AcessoId`: o usuário do ponto de vista do produto |
| `pessoa_id` | uuid | sim, para pessoas | `PessoaId` |
| `tenant_id` | uuid | sim | `EmpresaId`, que é o `TenantId` dos produtos |
| `name` | string | sim, para pessoas | Nome da pessoa |
| `preferred_username` | string | sim, para pessoas | Nome de usuário na empresa |
| `cargo` | string | sim, para pessoas | `Administrador`, `Gerente`, `Colaborador` ou `StaffTarsys` |
| `unidades` | array de uuid, ou a string `"*"` | sim, para pessoas | Unidades do acesso. `"*"` = todas (Administrador e suporte) |
| `amr` | array de string | sim, para pessoas | `["pwd"]` ou `["pwd","otp"]` |
| `act` | objeto | só no modo suporte | `{ "sub": <AcessoId do staff>, "name": "...", "suporte_id": <SessaoSuporteId> }` (RFC 8693), só no access token **[Definido na 006]** |
| `scope` | string | sim | Escopos concedidos, separados por espaço |

## Token de suporte **[Definido na 006]**

Quando o staff entra no CRM ou no Bot de um cliente pelo modo suporte ([fluxo 15](../front/15-modo-suporte-staff.md), [spec 006](../../specs/006-modo-suporte-staff/spec.md)):

- `sub`, `pessoa_id`, `name`, `preferred_username` e `amr` são **do staff** (o `sub` é o `AcessoId` dele na TARSYS).
- `tenant_id` = empresa cliente; `cargo = "Administrador"`; `unidades = "*"`; `aud` do produto da sessão.
- `act = { "sub", "name", "suporte_id" }` só no access token; o id token tem as mesmas claims de pessoa, sem `act`.
- **Prazos:** `exp` do access e do id token = mínimo entre `auth.tokenAcesso.minutos` e o fim previsto da sessão de suporte; o refresh nunca passa desse fim. Depois dele, renovação `invalid_grant` e novo authorize `access_denied`. A sessão dura `auth.suporte.duracaoMinutos` do Sistema (60 min; a empresa não muda).
- **Encerramento antes do prazo** (manual por qualquer staff, ou porque o acesso do staff foi revogado): `AcessoRevogado` com `motivo = "SuporteEncerrado"`, `tenantId` = empresa cliente, `acessoId` = staff, só para o produto da sessão. O produto aplica a regra do item 2 abaixo **na empresa do evento**; a sessão do staff no painel e outras sessões de suporte dele continuam valendo.
- Não se conferem os produtos liberados do staff nem o `MaxUsuarios` do cliente; licença suspensa ou vencida entra (somente leitura), cancelada ou empresa desativada recusa.

Exemplo (staff em modo suporte no Bot):

```json
{
  "iss": "https://login.tarsys.com.br",
  "aud": "TARSYSBOT",
  "sub": "0193a111-2222-7333-8444-555566667777",
  "pessoa_id": "0193a111-0000-7000-8000-000000000001",
  "tenant_id": "5b0e1f8a-3c2d-4e5f-8a9b-1c2d3e4f5a6b",
  "name": "Ana Staff",
  "preferred_username": "ana",
  "cargo": "Administrador",
  "unidades": "*",
  "amr": ["pwd", "otp"],
  "act": { "sub": "0193a111-2222-7333-8444-555566667777", "name": "Ana Staff", "suporte_id": "0193b2c4-7d1e-7a00-9c2b-3d4e5f6a7b8c" },
  "scope": "openid bot",
  "iat": 1797508800,
  "exp": 1797509400,
  "jti": "c0ffee00-0000-4000-8000-000000000002"
}
```

Exemplo (access token de uma gerente no CRM):

```json
{
  "iss": "https://login.tarsys.com.br",
  "aud": "CRM",
  "sub": "8a1c2b3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d",
  "pessoa_id": "1f2e3d4c-5b6a-4978-8695-a4b3c2d1e0f9",
  "tenant_id": "5b0e1f8a-3c2d-4e5f-8a9b-1c2d3e4f5a6b",
  "name": "Joana Souza",
  "preferred_username": "joana",
  "cargo": "Gerente",
  "unidades": ["7c6b5a49-3827-4615-9e8d-7c6b5a493827"],
  "amr": ["pwd", "otp"],
  "scope": "openid crm",
  "iat": 1797508800,
  "exp": 1797509400,
  "jti": "c0ffee00-0000-4000-8000-000000000001"
}
```

Token de client credentials (integração entre sistemas): `sub` = id do cliente OIDC, `tenant_id` = empresa dona da credencial (ausente na credencial de produto `crm-api`/`bot-api`), sem as claims de pessoa. **[Definido para `crm-api` e `bot-api`, spec 003 fase 10]**: `POST /connect/token` com `grant_type=client_credentials`, `client_id`, `client_secret` e, opcional, `scope=backoffice.configuracao` (sem `scope`, recebe esse). Token só de acesso (sem refresh), `aud = BACKOFFICE`, validade `auth.tokenAcesso.minutos` do sistema (10 min); o serviço pede outro quando vence. Segredo errado → `invalid_client`; escopo não liberado → 400 `invalid_request`. O token não abre a API do staff (403). A credencial de integração por empresa e produto está logo abaixo.

**Credencial de integração por empresa e produto [Definido na 009]:** o staff cria a credencial ([tela 21](../front/21-staff-credenciais-integracao.md), [contrato](credenciais-integracao-api.openapi.yaml)) e recebe `client_id` (`int-<produto em minúsculas>-<12 hex>`) e `client_secret` uma única vez. O produto chamador troca os dois em `POST /connect/token` com `grant_type=client_credentials` (o `scope` é opcional; sem ele vale o da credencial, `<produto em minúsculas>.integracao`). Token só de acesso (sem refresh), validade `auth.tokenAcesso.minutos`, `aud` = código do produto da credencial (o chamado), `tenant_id` = empresa dona, `sub` = `client_id`, sem claims de pessoa:

```json
{
  "iss": "https://login.tarsys.com.br",
  "aud": "CRM",
  "sub": "int-crm-3f9a0c71b2de",
  "tenant_id": "0193a100-5c2e-7a10-8f3b-2d9c4e6a1b07",
  "scope": "crm.integracao",
  "iat": 1797508800,
  "exp": 1797509400,
  "jti": "c0ffee00-0000-4000-8000-000000000002"
}
```

Credencial revogada, segredo antigo depois da troca ou empresa desativada → `invalid_client` (a empresa reativada volta a funcionar). Escopo diferente do da credencial → 400 (`invalid_scope` ou `invalid_request`). Quem valida é o produto chamado: confere `aud` e `scope` e usa `tenant_id` como a empresa da chamada. Tudo fica na auditoria da empresa ([tela 22](../front/22-staff-auditoria.md)).

## Clientes, audiências e escopos

| Cliente | Tipo | Fluxo | `aud` | Escopos |
|---|---|---|---|---|
| `crm-web` | público | Authorization Code + PKCE | `CRM` | `openid crm offline_access` |
| `bot-web` | público | Authorization Code + PKCE | `TARSYSBOT` | `openid bot offline_access` |
| `backoffice-web` | público | Authorization Code + PKCE | `BACKOFFICE` | `openid backoffice offline_access` (só `StaffTarsys`) |
| `conta-web` (área "Minha empresa") | público | Authorization Code + PKCE | `BACKOFFICE` | `openid backoffice.acessos offline_access` (Administrador e Gerente); `backoffice.financeiro` para as faturas, só Administrador **[Definido na 008]** |
| `crm-api`, `bot-api` | confidencial | Client credentials | `BACKOFFICE` | `backoffice.configuracao` |
| `<produto>-web` e `<produto>-api` (ex.: `agro-web`, `agro-api`) | público e confidencial | Authorization Code + PKCE; Client credentials | código do `Produto` do cliente (o `-api` recebe `BACKOFFICE`) | escopo do front (ex.: `agro`) e `backoffice.configuracao` **[Definido na 010]** |
| Credencial de integração (por empresa e produto) | confidencial | Client credentials | produto chamado | `<produto>.integracao` (ex.: `crm.integracao`) | **[Definido na 009]**

Os clientes `crm-*` e `bot-*` não são especiais: todo cliente de produto declara `Oidc:Clientes:<id>:Produto` na configuração, e esse produto precisa existir e ser licenciável no catálogo. Sem `Produto`, o login do cliente é recusado. O escopo do front de um produto novo também vem de `Oidc:Clientes:<id>:Escopos` (o servidor registra os escopos dos clientes configurados).

Escopos dos produtos `crm` e `bot`, e `offline_access` para receber o refresh token: **[Definido na 003]**. O cliente só recebe os escopos liberados para ele em `Oidc:Clientes:<id>:Escopos`. O refresh token é rotativo: cada uso gera um novo, e o reuso de um antigo revoga a família, mas só depois de 30 s: nesse intervalo repetir o token antigo (resposta perdida em rede ruim) ainda renova.

## O que o produto faz ao receber o token

1. Valida assinatura (JWKS), `iss`, `aud` igual ao próprio produto e `exp`. Falha → 401 `NAO_AUTORIZADO`.
2. Recusa se existir `AcessoRevogado` para o `sub` com `iat < revogadoEm` (comparação em segundos inteiros). → 401 `NAO_AUTORIZADO`.
3. Recusa se a configuração da empresa traz `empresa.ativa = false`. → 401 `NAO_AUTORIZADO`.
4. Aplica a licença pela configuração: cancelada bloqueia tudo; suspensa ou vencida deixa só leitura (ADR-0009 do CRM).
5. Usa `tenant_id` como `TenantId` (filtro global), `cargo` e `unidades` para autorização. Nunca aceita tenant vindo de header, rota ou corpo.
6. Cria ou atualiza o registro local do usuário (id = `sub`, nome = `name`). Com `act`, marca o usuário como suporte (nome "<name do act> (Suporte Tarsys)"), não conta para `MaxUsuarios` e grava o `act` em cada ação auditada.

## Regras para os fronts

- Renovar o token **só quando houve ação da pessoa** (clique, digitação, navegação) desde a última renovação. Renovar em segundo plano anula o tempo ocioso da sessão. **[Definido na 003]** Cada renovação conta como atividade; passado o ocioso ou o máximo do cargo, a renovação devolve `invalid_grant`.
- **[Definido na 011]** A validade do token e do refresh segue o **perfil de sessão do produto** (`aud`) e o cargo do acesso; campo vazio no perfil herda o parâmetro da empresa ou do Sistema. O mesmo login pode ter validades diferentes por produto (ex.: CRM com 2 h ocioso, Agro com 7 dias). Tetos: 7 dias de ocioso, 30 dias de máximo, token de 5 a 15 min. Só o staff define o perfil (`PUT /api/v1/produtos/{codigo}/sessao`). O token de serviço (client credentials) não muda. O `GET /api/v1/autenticacao/sessao` segue os parâmetros do Sistema; o authorize de um front de produto segue o perfil desse produto. App com fila offline renova ao sincronizar, e essa renovação conta como atividade.
- Sair = chamar `/connect/logout`. Isso encerra a sessão em `login.tarsys.com.br` e revoga os refresh tokens de todos os produtos abertos nela.
- Recusa no authorize (produto não liberado ou licença cancelada) volta como `error=access_denied` (erro OAuth, não ProblemDetails). O front mostra a mensagem.

## Desenvolvimento sem o Backoffice

Até o Backoffice ficar pronto, os produtos podem aceitar um emissor de desenvolvimento que gera tokens **com este mesmo formato**. **[Proposta]** O emissor aceito é configuração do produto, nunca fixo no código.

# 01 — Entrar num produto (OIDC Authorization Code + PKCE)

Fontes: [visão §4.2, §7.3, §7.4](../produto/visao-e-arquitetura.md), [ADR-0003](../adr/0003-tela-de-login-separada-no-host-do-emissor.md), [token.md](../contratos/token.md). Comum: [00 — Referência](00-referencia-comum.md) (§7 OIDC, §8 leitura do token, §9 erros OAuth).

## Quando acontece

A pessoa abre o front do CRM, do Bot, a área "Minha empresa" ou o painel do staff sem um token válido. É igual para todos os fronts: só mudam `client_id`, `scope` e `redirect_uri` (tabela de clientes em [00 §7](00-referencia-comum.md#7-oidc-nos-fronts-dos-produtos)).

## Diagrama

```mermaid
sequenceDiagram
    actor P as Pessoa
    participant FP as Front do produto
    participant BO as login.tarsys.com.br (Backoffice)
    participant FL as Front de login
    P->>FP: abre crm.tarsys.com.br
    FP->>FP: gera code_verifier, code_challenge (S256), state, nonce
    FP->>BO: redireciona: GET /connect/authorize?...
    alt sem sessão em login.tarsys.com.br
        BO-->>FL: 302 /entrar?retorno=<authorize>
        Note over FL: fluxos 02, 03, 05
        FL->>BO: GET <retorno>
    end
    alt produto liberado e licença não cancelada
        BO-->>FP: 302 redirect_uri?code=...&state=...
        FP->>FP: confere state
        FP->>BO: POST /connect/token (code + code_verifier)
        BO-->>FP: 200 access_token + refresh_token + id_token
        FP->>FP: confere nonce do id_token; guarda tokens (00 §7)
    else sem acesso ao produto
        BO-->>FP: 302 redirect_uri?error=access_denied&state=...
    end
```

## Estados da tela (front do produto)

| Estado | O que aparece |
|---|---|
| `verificando` | Tela em branco com indicador de carregamento enquanto procura um token guardado |
| `redirecionando` | "Entrando…" enquanto vai para `/connect/authorize` |
| `processando-callback` | "Entrando…" na rota `/callback` enquanto troca o código |
| `autenticado` | O produto |
| `acesso-negado` | Mensagem de acesso negado + botão **Sair** (fluxo 08) |
| `erro` | "Não foi possível entrar." + **Tentar de novo** (reinicia o fluxo) |

## Passo a passo

1. Sem token guardado (ou com refresh que falhou), o front gera `code_verifier`, `code_challenge`, `state` e `nonce` ([00 §7](00-referencia-comum.md#7-oidc-nos-fronts-dos-produtos)) e guarda `verifier`, `state`, `nonce` e a URL atual (para voltar a ela) em `sessionStorage`.
2. Redireciona o navegador para `/connect/authorize` (abaixo).
3. Sem sessão em `login.tarsys.com.br` (ou com sessão sem a etapa concluída), o Backoffice responde **302** para o front de login em `/entrar?retorno=<url do authorize, codificada>` **[Definido na 003]**. O endereço do front é configuração do ambiente (`Login:UrlFront`; em produção `https://login.tarsys.com.br/entrar`). O `retorno` é sempre um caminho relativo que começa com `/connect/authorize?`, montado pelo Backoffice; o front só navega para ele se começar assim. O front de login faz os fluxos 02, 03 e 05 e, no fim, navega para o `retorno`.
4. Com sessão, o Backoffice confere se o acesso tem o produto liberado e se a licença do produto não está `Cancelada`, e volta para `redirect_uri` com `code` e `state`. Quem já entrou no CRM e abre o Bot passa direto por aqui, sem tela. **[Definido]**
5. Na rota `/callback`, o front confere que `state` é igual ao guardado. Se não for, descarta e volta ao passo 1.
6. Troca o código no `/connect/token` (abaixo), confere que o `nonce` do `id_token` é o guardado, guarda os tokens ([00 §7](00-referencia-comum.md#7-oidc-nos-fronts-dos-produtos)), apaga `verifier`, `state` e `nonce`, e volta para a URL guardada no passo 1.

## Endpoints

### `GET https://login.tarsys.com.br/connect/authorize`

Redirecionamento do navegador (não é `fetch`).

| Parâmetro | Obrigatório | Valor |
|---|---|---|
| `client_id` | sim | `crm-web`, `bot-web`, `conta-web` ou `backoffice-web` |
| `response_type` | sim | `code` |
| `scope` | sim | Do cliente (00 §7). Ex.: `openid crm offline_access` |
| `redirect_uri` | sim | Exatamente a cadastrada no cliente |
| `code_challenge` | sim | base64url(SHA-256(code_verifier)), 43 caracteres |
| `code_challenge_method` | sim | `S256` (o `plain` é recusado) |
| `state` | sim | Aleatório, 32 bytes em base64url |
| `nonce` | sim | Aleatório, 32 bytes em base64url |
| `prompt` | não | `none`: tenta entrar sem tela; se não houver sessão, volta `error=login_required` no `redirect_uri` **[Definido na 003]** |
| `suporte_sessao_id` | não | Só `crm-web` e `bot-web`, só no modo suporte do staff: o id da sessão de suporte aberta no painel ([15](15-modo-suporte-staff.md)). Com ele o token sai para a empresa cliente, com `act`. Em outro cliente, ou com sessão inválida, vem `access_denied` com `error_description = "Sessão de suporte inválida."` **[Definido na 006]** |

```
GET https://login.tarsys.com.br/connect/authorize?client_id=crm-web&response_type=code
  &scope=openid%20crm%20offline_access&redirect_uri=https%3A%2F%2Fcrm.tarsys.com.br%2Fcallback
  &code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&code_challenge_method=S256
  &state=af0ifjsldkj&nonce=n-0S6_WzA2Mj
```

Resposta (redirecionamento para `redirect_uri`):

| Caso | Query string |
|---|---|
| Sucesso | `?code=<código, uso único, vale 5 min>&state=<o enviado>` |
| Recusa | `?error=access_denied&error_description=<texto>&state=<o enviado>` |
| `prompt=none` sem sessão | `?error=login_required&state=...` |

### `POST https://login.tarsys.com.br/connect/token` (troca do código)

Headers: `Content-Type: application/x-www-form-urlencoded`. CORS liberado só para a origem do cliente ([00 §4](00-referencia-comum.md#4-cors)). Sem segredo (cliente público).

| Campo | Obrigatório | Valor |
|---|---|---|
| `grant_type` | sim | `authorization_code` |
| `client_id` | sim | O mesmo do authorize |
| `code` | sim | O recebido no callback |
| `redirect_uri` | sim | A mesma do authorize |
| `code_verifier` | sim | O gerado no passo 1 |

```http
POST /connect/token
Content-Type: application/x-www-form-urlencoded

grant_type=authorization_code&client_id=crm-web&code=SplxlOBeZQQYbYS6WxSbIA&redirect_uri=https%3A%2F%2Fcrm.tarsys.com.br%2Fcallback&code_verifier=dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk
```

Resposta 200 (`application/json`):

| Campo | Tipo | Descrição |
|---|---|---|
| `access_token` | string (JWT) | Mandar como `Authorization: Bearer <token>` na API do produto. Claims: [00 §8](00-referencia-comum.md#8-como-o-front-lê-o-token) |
| `token_type` | string | `Bearer` |
| `expires_in` | int (segundos) | Validade do access token (600 = 10 min, pode mudar por empresa) |
| `refresh_token` | string opaca | Para renovar (fluxo 07). Muda a cada uso |
| `id_token` | string (JWT) | Traz `nonce`, `sub`, `name`. Usar no logout (`id_token_hint`) |
| `scope` | string | Escopos concedidos |

```json
{
  "access_token": "eyJhbGciOiJSUzI1NiIsImtpZCI6IjJmN2Mi...",
  "token_type": "Bearer",
  "expires_in": 600,
  "refresh_token": "CfDJ8N4dXq...",
  "id_token": "eyJhbGciOiJSUzI1NiIs...",
  "scope": "openid crm offline_access"
}
```

## Erros e o que a tela faz

| Erro | Onde | Quando | Tela |
|---|---|---|---|
| `access_denied` | callback | Produto não liberado para o acesso; licença `Cancelada`; cargo que não pode usar o cliente (Colaborador em `conta-web`, não staff em `backoffice-web`). Empresa desativada **não** cai aqui: a sessão dela já foi encerrada, o authorize manda para o front de login e o `entrar` responde `CREDENCIAIS_INVALIDAS` (fluxo 02) **[Definido na 004]** | Estado `acesso-negado`: "Você não tem acesso a este produto. Fale com o administrador da sua empresa." + **Sair** (fluxo 08) para entrar com outro usuário. **Não** reiniciar o login sozinho (vira laço) |
| `access_denied` (modo suporte) | callback | Com `suporte_sessao_id`: sessão de outro staff, encerrada ou vencida, de outro produto, id malformado, empresa desativada, licença cancelada, ou quem está logado não é staff. A descrição é sempre "Sessão de suporte inválida." **[Definido na 006]** | Estado do [15](15-modo-suporte-staff.md) `suporte-recusado`: link de volta ao painel. Não repetir o authorize |
| `login_required` | callback | Só com `prompt=none` | Reiniciar sem `prompt=none` |
| `state` diferente | callback | Aba antiga ou resposta adulterada | Descartar, voltar ao passo 1 sem mensagem |
| `nonce` diferente | depois do token | Resposta adulterada | Descartar os tokens, estado `erro` |
| 400 `invalid_grant` | `/connect/token` | Código vencido, já usado, ou `code_verifier` errado | Voltar ao passo 1 sem mensagem |
| 400 `invalid_client` / `invalid_request` | `/connect/token` | Erro de configuração do front | Estado `erro` e log no front |
| Erro de rede / CORS | `/connect/token` | Origem não cadastrada no cliente, sem internet | Estado `erro` |

```json
{ "error": "invalid_grant", "error_description": "The specified authorization code has already been redeemed." }
```

- Licença `Suspensa` ou vencida **deixa entrar**: o produto mostra o aviso de somente leitura (ADR-0009 do CRM). **[Definido]**

## Sessão e tempos

| Item | Valor |
|---|---|
| Access token | `auth.tokenAcesso.minutos` = 10 min (use `expires_in`) |
| Código de autorização | 5 min, uso único |
| Sessão em `login.tarsys.com.br` | Ocioso e máximo do cargo (fluxo 07) |

## Situação

**Definido e implementado na 003** (fase 3): authorize com PKCE `S256` (o `plain` é recusado), rota `/entrar?retorno=`, `prompt=none`, código de 5 min, `access_denied` por produto, licença ou cargo, e refresh rotativo de uso único (reusar um refresh já usado derruba a sessão daquele produto: o front volta ao login). **Empresa desativada:** quem tem sessão volta para o front de login, e o `entrar` responde `CREDENCIAIS_INVALIDAS`. Ocioso e máximo por cargo: fase 7 da 003 (fluxo 07).

# 08 — Sair

Fontes: [visão §7.3, §7.5](../produto/visao-e-arquitetura.md). Comum: [00 — Referência](00-referencia-comum.md) (§3 CSRF, §7 OIDC).

## Quando acontece

- A pessoa clica **Sair** num produto, na "Minha empresa" ou no painel do staff (**logout OIDC**).
- A pessoa clica **Sair** / **Entrar com outro usuário** numa tela do próprio front de login (etapa do código, troca de senha, `access_denied`) (**sair do login**).

## Diagrama

```mermaid
sequenceDiagram
    actor P as Pessoa
    participant FP as Front do produto
    participant BO as login.tarsys.com.br
    participant OUT as Outros produtos abertos
    P->>FP: Sair
    FP->>FP: apaga access, refresh e id token
    FP->>BO: redireciona: GET /connect/logout?id_token_hint=...&post_logout_redirect_uri=...
    BO->>BO: apaga a sessão do login; revoga os refresh tokens de TODOS os produtos da sessão
    BO-->>FP: 302 post_logout_redirect_uri
    Note over OUT: na próxima renovação: invalid_grant → fluxo 07 (sessão encerrada)
```

## Estados da tela

| Estado | O que aparece |
|---|---|
| `saindo` | "Saindo…" enquanto redireciona |
| `saiu` | A página de `post_logout_redirect_uri` (ex.: a inicial do produto, com botão **Entrar**) |

Sair **não** mostra erro: se o redirecionamento falhar, o front já apagou os tokens e mostra o estado `saiu` mesmo assim.

## Passo a passo

**Logout OIDC (fronts dos produtos):**
1. Apagar `access_token`, `refresh_token` e `id_token` (guardar o `id_token` numa variável só para o passo 2).
2. Avisar as outras abas do mesmo produto (`BroadcastChannel`) para apagarem também. **[Proposta]**
3. Redirecionar para `/connect/logout`.

**Sair do login (front de login):** `POST /api/v1/autenticacao/sair` e voltar para `/entrar` (mantendo o `retorno`, se houver).

## Endpoints

### `GET https://login.tarsys.com.br/connect/logout` **[Definido]**

Redirecionamento do navegador.

| Parâmetro | Obrigatório | Valor |
|---|---|---|
| `id_token_hint` | sim | O `id_token` da sessão |
| `post_logout_redirect_uri` | sim | Exatamente a cadastrada no cliente ([00 §7](00-referencia-comum.md#7-oidc-nos-fronts-dos-produtos)) |
| `client_id` | sim | Do front |
| `state` | não | Volta igual no redirecionamento |

```
GET https://login.tarsys.com.br/connect/logout?id_token_hint=eyJhbGciOi...
  &post_logout_redirect_uri=https%3A%2F%2Fcrm.tarsys.com.br%2F&client_id=crm-web
```

### `POST https://login.tarsys.com.br/api/v1/autenticacao/sair` **[Definido na 003]**

Headers: `X-CSRF-TOKEN`; `credentials: "include"`. Corpo vazio. Resposta **204** (também sem sessão: é idempotente); apaga o cookie `tarsys.sessao` e encerra a sessão de login, e com ela a renovação de **todos os produtos** abertos nela. Uso: o botão **Entrar com outro usuário** do front de login (fluxo 03).

### `POST https://login.tarsys.com.br/connect/revoke` (opcional) **[Definido na 003]**

Antes do redirecionamento, o front pode revogar o refresh token explicitamente: `token=<refresh_token>&token_type_hint=refresh_token&client_id=crm-web` (form-urlencoded). Resposta 200 sempre.

## Erros e o que a tela faz

| Caso | Tela |
|---|---|
| `post_logout_redirect_uri` não cadastrada | **400** `invalid_request` do servidor OIDC, sem redirecionar (erro de configuração do front). Sem `post_logout_redirect_uri`, o Backoffice volta para o front de login (`/entrar`) |
| Rede | Estado `saiu` mesmo assim (os tokens já foram apagados) |

## Sessão e tempos

Nenhum tempo. Sair de um produto tira a pessoa de **todos os produtos abertos na mesma sessão de login** (`login.tarsys.com.br`). **[Definido]**

## Situação

**Definido e implementado na 003** (fase 7): `/connect/logout` (encerra a sessão de login e volta para o `post_logout_redirect_uri` com o `state`), `POST /sair` sem corpo e idempotente, `/connect/revoke` do refresh. Os access tokens já emitidos valem até vencer (no máximo `auth.tokenAcesso.minutos`); a renovação deles falha na hora.

# 00 — Referência técnica comum a todos os fluxos

Tudo o que os fluxos 01 a 09 usam e que é igual em todos eles. Cada fluxo repete o que é específico dele (campos, erros, telas) e aponta para cá o que é comum.

Marcação: **[Definido]** decidido; **[Proposta]** proposta do back, pode mudar na spec indicada; **[Spec NNN]** fechado na spec dessa feature.

## 1. Endereços

| Ambiente | Emissor / API de autenticação | Observação |
|---|---|---|
| Produção | `https://login.tarsys.com.br` | Domínio a registrar [Lucas] |
| Desenvolvimento | `https://localhost:5001` (HTTP em `http://localhost:5000`) | **[Definido na 001]** |
| Homologação | `https://backoffice-server-vd01.onrender.com` | Render, em Staging ([homologacao-render.md](../processo/homologacao-render.md)) |

| Prefixo | O que é | Quem chama |
|---|---|---|
| `/api/v1/autenticacao/*` | API do front de login | Só o front de login, no mesmo host |
| `/api/v1/empresa`, `/api/v1/acessos*` | API da área "Minha empresa" (fluxo 09, **[Definido na 005]**) | Front de login (área "Minha empresa"), com Bearer token do `conta-web` |
| `/connect/*` | Endpoints OIDC | Navegador (redirecionamento) e fronts dos produtos |
| `/.well-known/openid-configuration`, `/.well-known/jwks` | Descoberta e chaves públicas | Biblioteca OIDC dos fronts, APIs dos produtos |
| `/openapi/v1.json`, `/scalar/v1` | Contrato OpenAPI e tela do Scalar para explorar e chamar a API (a do staff com o header `X-Chave-Staff`; a de autenticação com o `X-CSRF-TOKEN`, seção 3). Só fora de Production | Quem desenvolve o front |

## 2. Cookies do login (só em `login.tarsys.com.br`)

O front **nunca lê nem grava** esses cookies; só manda as chamadas com `credentials: "include"`.

| Cookie | Para quê | Flags |
|---|---|---|
| `tarsys.sessao` | Sessão do login (parcial enquanto falta etapa, completa depois) | `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`, sem `Domain` (só o host `login.tarsys.com.br`), sem prazo (some ao fechar o navegador) |
| `tarsys.csrf` | Par do token antiforgery | `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/` |

Os dois **[Definido na 003]**. Só em Staging (homologação) saem com `SameSite=None` (seção 2.2).

`SameSite=Lax` é necessário porque a sessão precisa sobreviver ao redirecionamento de volta do produto para `/connect/authorize`.

### 2.1 Acesso do painel do staff **[Definido na 003; chave: Lucas, 02/12]**

**Padrão (003):** o painel entra pelo fluxo 01 com `client_id=backoffice-web` (o staff passa pelo código do e-mail) e chama a API administrativa (`/api/v1/empresas`, `/api/v1/licencas`, `/api/v1/produtos`, `/api/v1/empresas/{id}/acessos`) com `Authorization: Bearer <access token>`. O token precisa ser do `backoffice-web` (`aud = BACKOFFICE`, `cargo = StaffTarsys`); de outro cliente ou cargo → **403** `PROIBIDO`. Renovar como no fluxo 07.

**Provisório (até o painel do staff ter login, fora de produção):** o mesmo acesso com um header:

| Header | Valor | Onde vale |
|---|---|---|
| `X-Chave-Staff` | A chave do ambiente (32+ caracteres), entregue fora do repositório | Desenvolvimento (`https://localhost:5001`) e homologação (Staging, URL na seção 1) |

- **Production nunca aceita a chave**: toda chamada responde 401.
- Sem o header ou com a chave errada → **401** com `code = "NAO_AUTORIZADO"` (ProblemDetails, seção 5). A tela mostra "Chave do staff inválida ou ausente" e pede a chave de novo.
- Guardar a chave **só em memória** (ou `sessionStorage` durante a sessão do navegador); nunca em `localStorage`, no código do front, em log ou em URL.
- O header continua aceito fora de produção **até o painel do staff ter login** [Lucas, 06/12, Q1 da 005], para o painel não quebrar enquanto o login do front fica pronto; cada uso gera um aviso no log da API. Com `Authorization: Bearer` no pedido, vale o token (a chave é ignorada). [Lucas, 02/12]

### 2.2 Front de login na homologação (Staging) **[Lucas, 02/12; Spec 003, FR-011a]**

Na homologação a API fica no Render (`https://<servico>.onrender.com`) e o front de login em outro endereço (ex.: `http://localhost:5173` na máquina de quem desenvolve). Há duas configurações; a **padrão** é a primeira.

**Configuração 1 — cookie entre origens (padrão na homologação):**

- A API, **só em Staging**, grava `tarsys.sessao` e `tarsys.csrf` com `SameSite=None; Secure` e aceita CORS **com credenciais** em `/api/v1/autenticacao/*` **só** das origens configuradas na API (`Cors__Origens__0`, `__1`...). Origem fora da lista: o navegador bloqueia.
- O front chama a URL completa da API (`https://<servico>.onrender.com/api/v1/autenticacao/...`) com `credentials: "include"` e manda o `X-CSRF-TOKEN` como em produção (seção 3). CSRF continua obrigatório.
- `Secure` exige HTTPS na API (o Render já serve HTTPS). O front em `http://localhost` funciona porque o cookie é da API.
- **Risco:** navegadores que bloqueiam cookies de terceiros (Safari, aba anônima, versões futuras do Chrome) recusam esse cookie; o sintoma é `entrar` responder 200 e a etapa seguinte voltar sem sessão. Nesse caso, use a configuração 2.

**Configuração 2 — proxy do servidor de desenvolvimento (alternativa, igual à produção):**

- O servidor de desenvolvimento do front encaminha `/api`, `/connect` e `/.well-known` para a API do Render. Para o navegador, tudo fica na origem do front (como em `login.tarsys.com.br`), e os cookies são de primeira parte. Exemplo com Vite (`vite.config.ts`):

  ```ts
  server: {
    proxy: {
      "/api": { target: "https://<servico>.onrender.com", changeOrigin: true, secure: true },
      "/connect": { target: "https://<servico>.onrender.com", changeOrigin: true, secure: true },
      "/.well-known": { target: "https://<servico>.onrender.com", changeOrigin: true, secure: true },
    },
  },
  ```

- O front chama caminhos relativos (`/api/v1/autenticacao/...`). Nada muda na API.

Em **Production** nada disso existe: front e API no mesmo host, `SameSite=Lax` e sem CORS em `/api/v1/autenticacao/*`.

## 3. CSRF (antiforgery)

**[Definido na 003]**

1. O front de login chama `GET /api/v1/autenticacao/sessao` ao abrir qualquer tela.
2. A resposta traz `csrf` (string opaca). O Backoffice grava o cookie `tarsys.csrf`.
3. Todo `POST` em `/api/v1/autenticacao/*` manda o header `X-CSRF-TOKEN: <csrf>`.
4. Sem o header, ou com valor errado: **400** com `code = "VALIDACAO"` e `errors.csrf`. A tela recarrega o `csrf` e tenta **uma** vez de novo.
5. O mesmo `csrf` vale para todas as chamadas da tela, antes e depois do `entrar`: não precisa buscar um novo a cada `POST`. Ele só é aceito junto com o cookie `tarsys.csrf` do mesmo navegador. Numa ferramenta (Scalar, PowerShell), o `GET /sessao` e os `POST` precisam usar a mesma sessão de cookies e os mesmos headers de autenticação: pegar o `csrf` com o `X-Chave-Staff` ligado e mandar o `POST` sem ele (ou o contrário) dá 400 `errors.csrf`.

A API da "Minha empresa" (`/api/v1/acessos*`) usa Bearer token e **não** precisa de CSRF.

## 4. CORS

- `/api/v1/autenticacao/*`: **sem CORS** em produção. Só o front de login, no mesmo host, chama. **[Definido]** Exceção: na homologação, CORS com credenciais para as origens configuradas (seção 2.2).
- `/connect/token` e `/connect/revoke`: CORS liberado **só** para as origens cadastradas em cada cliente OIDC (ex.: `https://crm.tarsys.com.br` para `crm-web`). **[Definido]** Origem não cadastrada → o navegador bloqueia (o front vê erro de rede).
- `/connect/authorize` e `/connect/logout`: são redirecionamentos do navegador, sem CORS.

## 5. Formato de erro (ProblemDetails)

Toda resposta de erro da API (`/api/v1/*`) é `application/problem+json` (RFC 9457). Os endpoints `/connect/*` seguem o formato OAuth (seção 9).

| Campo | Tipo | Sempre | Descrição |
|---|---|---|---|
| `type` | string (URL) | sim | `https://tarsys.com.br/erros/<code>` |
| `title` | string | sim | Texto curto. **Não** usar para decidir nada: pode mudar |
| `status` | int | sim | Mesmo valor do HTTP |
| `detail` | string | não | Explicação. Pode mudar. **Nunca** vem em `ERRO_INTERNO` (500), para não vazar detalhe interno |
| `instance` | string | sim | Caminho chamado |
| `code` | string | sim | **Estável.** É o que a tela trata |
| `correlationId` | string | sim | Mostrar ao usuário em erro 500 |
| `errors` | objeto `campo → string[]` | em `VALIDACAO` e em `LIMITE_LICENCA_ATINGIDO` | Mensagens por campo, com o nome do campo do corpo (camelCase). No limite da licença: `produtos` (os produtos sem vaga) ou `unidades` **[Definido na 007]** |

```json
{
  "type": "https://tarsys.com.br/erros/VALIDACAO",
  "title": "Dados inválidos",
  "status": 400,
  "instance": "/api/v1/autenticacao/entrar",
  "code": "VALIDACAO",
  "correlationId": "req-7f3a",
  "errors": { "codigoEmpresa": ["Informe o código da empresa."] }
}
```

Limite da licença (spec 007): o mesmo formato, com `errors` dizendo o que não coube.

```json
{
  "type": "https://tarsys.com.br/erros/LIMITE_LICENCA_ATINGIDO",
  "title": "Limite da licença atingido",
  "status": 422,
  "detail": "A licença não tem vaga de usuário para TARSYSBOT. Libere uma vaga ou peça um limite maior.",
  "instance": "/api/v1/acessos",
  "code": "LIMITE_LICENCA_ATINGIDO",
  "correlationId": "req-81c2",
  "errors": { "produtos": ["TARSYSBOT"] }
}
```

Catálogo completo: [`docs/contratos/erros.md`](../contratos/erros.md). O header `X-Correlation-Id` volta em **toda** resposta com o mesmo valor de `correlationId`; o front pode mandar o seu (até 64 caracteres `[A-Za-z0-9._-]`), senão o Backoffice gera. **[Definido na 001]**

**Comportamento comum de tela** (vale para todos os fluxos, a menos que o fluxo diga outra coisa):

| `code` | HTTP | Tela |
|---|---|---|
| `VALIDACAO` | 400 | Mensagem embaixo de cada campo de `errors`; foco no primeiro |
| `NAO_AUTORIZADO` | 401 | Sessão ou token acabou: reiniciar o login (fluxo 01) |
| `PROIBIDO` | 403 | "Você não tem permissão para isso." |
| `LIMITE_LICENCA_ATINGIDO` | 422 | A licença não tem vaga (usuários ou unidades). Mostre o `detail` e marque o campo de `errors` (`produtos` ou `unidades`). Não tente de novo: só passa depois de liberar uma vaga ou de a Tarsys subir o limite **[Definido na 007]** |
| `MUITAS_TENTATIVAS` | 429 | Ver seção 6 |
| `GATEWAY_INDISPONIVEL` | 503 | O meio de pagamento (Mercado Pago) não respondeu ou recusou: "O meio de pagamento não respondeu. Tente de novo em alguns minutos." Botão **Tentar de novo**; nada mudou no Backoffice ([20](20-minha-empresa-faturas.md)) **[Definido na 008]** |
| `ERRO_INTERNO` | 500 | "Algo deu errado. Informe este código ao suporte: <correlationId>." Botão **Tentar de novo** |
| erro de rede / timeout | — | "Sem conexão com o servidor. Verifique a internet." Botão **Tentar de novo** |

## 6. Limite de tentativas (429)

Resposta 429 com `code = "MUITAS_TENTATIVAS"` e header **`Retry-After: <segundos>`**. A tela desabilita o botão e mostra contagem regressiva: "Muitas tentativas. Tente de novo em 2 min."

| Endpoint | Limite por IP (janela deslizante de 1 min) | Situação |
|---|---|---|
| `POST /autenticacao/entrar` | 10 | **[Definido, Spec 003 fase 8]** |
| `POST /autenticacao/codigo` | 10 (além das 5 tentativas por código) | **[Definido, Spec 003 fase 8]** |
| `POST /autenticacao/codigo/reenviar` | 5 (além de 1 a cada 60 s por sessão) | **[Definido, Spec 003 fase 8]** |
| `POST /autenticacao/esqueci-senha` | 5 | **[Definido, Spec 003 fase 8]** |
| `POST /autenticacao/convite`, `/ativar`, `/redefinir-senha` | 10 | **[Definido, Spec 003 fase 8]** |
| `POST /connect/token` | 30 | **[Definido, Spec 003 fase 8]** |

Os números ficam na configuração da API (seção `LimiteTentativas`) e podem mudar sem aviso: o front não deve fixá-los, usa sempre o `Retry-After`. Atrás do proxy, o IP é o do cliente (cabeçalho `X-Forwarded-For` aceito só do proxy configurado).

## 7. OIDC nos fronts dos produtos

**Biblioteca:** usar uma biblioteca OIDC certificada para SPA (ex.: `oidc-client-ts`) em vez de implementar à mão. **[Proposta]** A configuração vem de `/.well-known/openid-configuration`.

**Clientes** **[Definido na 003]**. A tabela traz os valores de produção; em cada ambiente, os endereços de cada cliente são configuração da API (`Oidc__Clientes__<client_id>__RedirectUris__0`, `__PostLogoutRedirectUris__0`, `__Origens__0`). Na homologação: [homologacao-render.md, seção 6](../processo/homologacao-render.md#6-testar-o-login-sem-front).

| `client_id` | Front | `scope` | `redirect_uri` (produção) | `post_logout_redirect_uri` |
|---|---|---|---|---|
| `crm-web` | CRM | `openid crm offline_access` | `https://crm.tarsys.com.br/callback` | `https://crm.tarsys.com.br/` |
| `bot-web` | Bot | `openid bot offline_access` | `https://bot.tarsys.com.br/callback` | `https://bot.tarsys.com.br/` |
| `conta-web` | Minha empresa | `openid backoffice.acessos offline_access` | `https://login.tarsys.com.br/minha-empresa/callback` | `https://login.tarsys.com.br/` |
| `backoffice-web` | Painel do staff | `openid backoffice offline_access` | a definir | a definir |

Subdomínios dos produtos: **[Builder]** (visão §11). Todos são **clientes públicos** (sem segredo): a segurança vem do PKCE.

**PKCE (S256)** — gerado a cada login:

```js
// code_verifier: 43 a 128 caracteres [A-Z a-z 0-9 - . _ ~]
const verifier = base64url(crypto.getRandomValues(new Uint8Array(32)));
const challenge = base64url(new Uint8Array(
  await crypto.subtle.digest("SHA-256", new TextEncoder().encode(verifier))));
// base64url = base64 com + → -, / → _, sem "="
```

- `state`: aleatório de 32 bytes, guardado em `sessionStorage` junto com o `verifier`; conferir na volta.
- `nonce`: aleatório de 32 bytes; conferir que o `id_token` traz o mesmo `nonce`.

**Onde guardar os tokens** **[Proposta]**:

| Token | Onde | Por quê |
|---|---|---|
| `access_token` | Memória (variável JS) | Vale 10 min; some ao fechar a aba, e o refresh recria |
| `refresh_token` | `sessionStorage` (ou o armazenamento da biblioteca OIDC) | Sobrevive ao recarregar a página; some ao fechar a aba |
| `id_token` | Memória | Só para ler `name` e para o logout (`id_token_hint`) |
| `code_verifier`, `state`, `nonce` | `sessionStorage`, apagar depois do callback | Usados uma vez |

Nunca em `localStorage`, cookie legível por JS, log ou analytics.

## 8. Como o front lê o token

O front **não valida** a assinatura (quem valida é a API do produto). Ele só decodifica o payload do `access_token` (ou do `id_token`) para montar a tela. Tabela completa: [`docs/contratos/token.md`](../contratos/token.md#claims-do-access-token).

| Claim | O front usa para |
|---|---|
| `name` | Nome no canto da tela |
| `preferred_username` | "Entrou como joana" |
| `cargo` | Mostrar ou esconder menus (a API do produto recusa de qualquer jeito) |
| `unidades` | Seletor de unidade; `"*"` = todas |
| `tenant_id` | Não mostrar; só para logs do front |
| `act` | Só no token de suporte (objeto `{ "sub", "name", "suporte_id" }`, RFC 8693): faixa fixa "Modo suporte Tarsys — <act.name>" em todas as telas. **[Definido na 006]**, fluxo [15](15-modo-suporte-staff.md) |
| `exp` | Quando renovar (fluxo 07). Preferir `expires_in` da resposta do token |

## 9. Erros OAuth (endpoints `/connect/*`)

| Onde | Formato | Códigos usados |
|---|---|---|
| Volta do `/connect/authorize` | Query string: `?error=<code>&error_description=...&state=...` | `access_denied`, `login_required` (com `prompt=none`), `invalid_request` |
| `POST /connect/token` | JSON 400: `{ "error": "<code>", "error_description": "..." }` | `invalid_grant`, `invalid_client`, `invalid_request` |

Tratamento de cada um: fluxos 01 e 07.

## 10. Diagrama geral

```mermaid
sequenceDiagram
    actor P as Pessoa
    participant FP as Front do produto
    participant FL as Front de login
    participant BO as Backoffice
    participant API as API do produto
    P->>FP: abre o produto
    FP->>BO: GET /connect/authorize (PKCE)
    BO-->>FL: 302 /entrar?retorno=... (sem sessão)
    P->>FL: código da empresa + usuário + senha
    FL->>BO: POST /api/v1/autenticacao/entrar
    BO-->>FL: etapa CodigoEmail / TrocarSenha / Concluido
    FL->>BO: GET retorno (/connect/authorize)
    BO-->>FP: 302 callback?code=...&state=...
    FP->>BO: POST /connect/token (code + verifier)
    BO-->>FP: access_token (10 min) + refresh_token
    FP->>API: Authorization: Bearer access_token
```

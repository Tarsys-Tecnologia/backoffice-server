# 07 — Renovação do token e tempos de sessão

Fontes: [visão §7.5](../produto/visao-e-arquitetura.md), [ADR-0004](../adr/0004-token-curto-e-evento-acesso-revogado.md), [ADR-0010](../adr/0010-tempos-de-sessao-como-parametros.md), [token.md](../contratos/token.md#regras-para-os-fronts). Comum: [00 — Referência](00-referencia-comum.md) (§7 armazenamento de tokens, §9 erros OAuth).

## Quando acontece

O tempo todo em que a pessoa usa um produto (CRM, Bot, "Minha empresa", painel do staff). O access token vale 10 minutos e é renovado com o refresh token.

## A regra principal: renovar só com atividade [Definido, contrato entre projetos]

O front **só renova o token se houve ação da pessoa** (clique, tecla, navegação de rota) desde a última renovação. Renovar em segundo plano sem atividade (timer, aba parada) anula o tempo ocioso: a sessão de quem largou o computador nunca venceria.

**Não conta como atividade:** movimento do mouse sem clique, rolagem automática, polling, WebSocket, foco da janela.

## Diagrama

```mermaid
sequenceDiagram
    actor P as Pessoa
    participant FP as Front do produto
    participant BO as Backoffice (/connect/token)
    participant API as API do produto
    P->>FP: clica, digita, navega
    FP->>FP: houveAtividade = true
    FP->>API: chamada com Bearer
    alt access token perto de vencer (≤ 60 s) ou API respondeu 401
        alt houveAtividade
            FP->>BO: POST /connect/token (grant_type=refresh_token)
            alt sessão ainda vale
                BO-->>FP: 200 access_token + refresh_token NOVO
                FP->>FP: troca os dois; houveAtividade = false
            else ocioso/máximo passou, revogado, logout
                BO-->>FP: 400 invalid_grant
                FP->>FP: apaga tokens → fluxo 01
            end
        else sem atividade
            FP->>FP: deixa vencer → "Sessão expirou por inatividade"
        end
    end
```

## Estados da tela

| Estado | O que aparece |
|---|---|
| `ativo` | O produto, normal |
| `renovando` | Nada visível (a chamada que falhou com 401 espera a renovação e é repetida uma vez) |
| `expirou-inatividade` | Modal: "Sua sessão expirou por inatividade." Botão **Entrar de novo** → fluxo 01 (voltando para a mesma rota) |
| `sessao-encerrada` | Modal: "Sua sessão foi encerrada. Entre de novo." (revogação, logout em outra aba, máximo do turno) → fluxo 01 |

Aviso antes de expirar ("Sua sessão vai expirar em 1 minuto"): **não** é obrigatório e **não** pode renovar sozinho; se existir, só o clique em **Continuar** conta como atividade. **[Proposta]**

## Passo a passo

1. Registrar atividade: listeners de `click`, `keydown` e mudança de rota marcam `houveAtividade = true`.
2. Agendar a verificação para `expires_in − 60 s` depois de cada token recebido.
3. Na verificação (ou quando a API responder 401):
   - `houveAtividade` → renovar (abaixo), trocar **os dois** tokens, zerar `houveAtividade`, repetir a chamada que falhou (uma vez);
   - sem atividade → não renovar; ao vencer, estado `expirou-inatividade`.
4. `invalid_grant` na renovação → apagar tokens, estado `sessao-encerrada`.

**Várias abas** **[Proposta]:** o refresh token é **rotativo** e o reuso de um antigo **revoga a família inteira** (derruba a sessão em todas as abas), mas só depois de **30 s** da primeira renovação: se a resposta se perder na rede, o app pode repetir o token antigo nesse intervalo e seguir logado. As abas do mesmo produto precisam compartilhar o refresh token e renovar uma de cada vez: trava com Web Locks (`navigator.locks.request("tarsys-refresh", ...)`) e aviso do token novo às outras abas por `BroadcastChannel`. A atividade de qualquer aba conta para todas.

## Endpoints

### `POST https://login.tarsys.com.br/connect/token` (renovação)

Headers: `Content-Type: application/x-www-form-urlencoded`. CORS só para a origem do cliente.

| Campo | Obrigatório | Valor |
|---|---|---|
| `grant_type` | sim | `refresh_token` |
| `client_id` | sim | `crm-web`, `bot-web`, `conta-web` ou `backoffice-web` |
| `refresh_token` | sim | O último recebido |

```http
POST /connect/token
Content-Type: application/x-www-form-urlencoded

grant_type=refresh_token&client_id=crm-web&refresh_token=CfDJ8N4dXq...
```

Resposta 200: mesmos campos do fluxo 01 (`access_token`, `token_type`, `expires_in`, `refresh_token` **novo**, `id_token`, `scope`).

```json
{ "access_token": "eyJhbGciOi...", "token_type": "Bearer", "expires_in": 600, "refresh_token": "CfDJ8P7kLm...", "id_token": "eyJhbGciOi...", "scope": "openid crm offline_access" }
```

## Erros e o que a tela faz

| Erro | HTTP | Quando | Tela |
|---|---|---|---|
| `invalid_grant` | 400 | Ocioso passou; máximo (turno) passou; acesso revogado (desativado, alterado, senha trocada); logout; licença cancelada; refresh token antigo reusado | Estado `sessao-encerrada` (ou `expirou-inatividade`, se o front sabe que não houve atividade) |
| `invalid_grant` (token de suporte) | 400 | A sessão de suporte venceu ou foi encerrada (manual ou pela revogação do acesso do staff) **[Definido na 006]** | Estado `suporte-encerrado` do [15](15-modo-suporte-staff.md); não tentar novo authorize |
| `NAO_AUTORIZADO` (ProblemDetails da API do produto) | 401 | Token vencido; `AcessoRevogado` recebido pelo produto; empresa desativada | Tentar **uma** renovação; se falhar, estado `sessao-encerrada` |
| Erro de rede | — | Sem internet | Manter os tokens e tentar de novo na próxima ação; não deslogar |

```json
{ "error": "invalid_grant", "error_description": "The specified refresh token is no longer valid." }
```

## Sessão e tempos

| Cargo | Ocioso (sem renovar) | Máximo (desde o login) |
|---|---|---|
| Colaborador | `auth.sessao.colaborador.ociosoMinutos` = 120 min (5–240) | `auth.sessao.colaborador.maximoHoras` = 12 h (1–16), o turno |
| Administrador, Gerente, Staff | `auth.sessao.privilegiada.ociosoMinutos` = 30 min (5–60) | `auth.sessao.privilegiada.maximoHoras` = 12 h (1–12) |

| Item | Valor |
|---|---|
| Access token | `auth.tokenAcesso.minutos` = 10 min (5–15) |
| Renovar a partir de | 60 s antes de vencer **[Proposta]** |
| Revogação | Desativar ou alterar o acesso, trocar ou redefinir a senha (ou gerar senha provisória) encerram a sessão em todos os produtos: na hora (evento `AcessoRevogado`, segundos) ou, no pior caso, até o token de acesso do produto vencer (até 15 min; 10 min por padrão) |


**Token de suporte (006):** `expires_in` e a validade do refresh nunca passam do fim previsto da sessão de suporte; perto do fim, o `expires_in` é menor que o normal. O front não fixa 600: usa o `expires_in` que vier ([15](15-modo-suporte-staff.md)).

**Perfil por produto (011):** os tempos acima são o padrão. Cada produto pode ter um perfil de sessão definido pelo staff (token, ocioso e máximo por cargo, com tetos de 7 dias de ocioso e 30 de máximo); campo vazio herda o padrão. Com o mesmo login, o CRM pode vencer em 2 h ocioso e o Agro em 7 dias, cada refresh token com a validade do seu produto. O token de serviço não muda. O `GET /api/v1/autenticacao/sessao` segue os parâmetros do Sistema; o authorize de um front de produto segue o perfil desse produto. App com fila offline renova ao sincronizar (conta como atividade).

Os valores mudam por empresa e por produto (só o staff altera). O front **nunca fixa esses números**: usa `expires_in` e trata `invalid_grant`.

## Situação

Definido (Lucas, 26/11) e **implementado na 003** (fase 7): a cada renovação o Backoffice confere o ocioso (desde a última renovação) e o máximo (desde o início da sessão) do cargo, pelos parâmetros da empresa; recusa vem como `invalid_grant` e o front volta ao login. Cada renovação (e cada authorize) conta como atividade. O refresh tem validade igual ao ocioso e nunca passa do fim do turno. A sessão em `login.tarsys.com.br` segue os mesmos tempos (`GET /sessao` responde `autenticado: false` depois deles). Trava entre abas e janela de 60 s: **[Proposta]** para o front.

**Implementado na 004 (US3):** ao desativar ou alterar o acesso (cargo, unidades, produtos), trocar ou redefinir a senha ou gerar senha provisória, o Backoffice revoga os refresh tokens e manda `AcessoRevogado` a cada produto do cliente que a pessoa tinha (CRM, Bot). A API do produto passa a recusar com **401** todo token emitido antes da revogação; o front tenta **uma** renovação, que volta `invalid_grant`, e cai em `sessao-encerrada`. O login seguinte gera token novo, aceito normalmente. Logout, ocioso e reuso de refresh não mandam o evento (o token curto vence sozinho). Empresa desativada também vira 401 nos produtos (detalhe no fluxo 10, com a US5 da 004).

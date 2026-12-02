# 03 — Código por e-mail (2FA)

Fontes: [visão §7.3](../produto/visao-e-arquitetura.md), [ADR-0006](../adr/0006-2fa-por-codigo-no-email.md). Comum: [00 — Referência](00-referencia-comum.md) (§3 CSRF, §5 erros, §6 limites).

## Quando acontece

O `entrar` (fluxo 02) respondeu `etapa: "CodigoEmail"`. Obrigatório para **Administrador**, **Gerente** e **Staff Tarsys**, e para o Colaborador que ligou o 2FA no próprio cadastro. Pedido **a cada novo login** (sessão nova em `login.tarsys.com.br`), sem "lembrar este computador". **[Definido]** O Backoffice já enviou o código quando respondeu o `entrar`.

## Diagrama

```mermaid
sequenceDiagram
    actor P as Pessoa
    participant FL as Front de login
    participant BO as Backoffice
    participant E as E-mail
    BO->>E: código de 6 dígitos (enviado no entrar)
    FL->>BO: GET /sessao
    BO-->>FL: { etapa:"CodigoEmail", emailMascarado, csrf }
    P->>FL: digita o código
    FL->>BO: POST /api/v1/autenticacao/codigo
    alt código certo
        BO-->>FL: 200 { etapa: "Concluido" | "TrocarSenha" }
    else errado ou vencido
        BO-->>FL: 401 CODIGO_INVALIDO
    end
    opt reenviar (após 60 s)
        FL->>BO: POST /api/v1/autenticacao/codigo/reenviar
        BO-->>FL: 202
        BO->>E: código novo (o anterior deixa de valer)
    end
```

## Estados da tela

| Estado | O que aparece |
|---|---|
| `aguardando-codigo` | "Enviamos um código para j•••@exemplo.com.br. Ele vale 10 minutos." Campo de 6 dígitos (teclado numérico, `autocomplete="one-time-code"`), botão **Confirmar**, botão **Reenviar código** desabilitado com contagem de 60 s, link **Entrar com outro usuário** (fluxo 08, `POST /sair`) |
| `enviando` | Botão desabilitado com indicador |
| `codigo-invalido` | "Código incorreto ou vencido." Campo limpo, foco no campo |
| `reenviado` | "Enviamos um novo código." e nova contagem de 60 s |
| `sessao-expirada` | "Sua sessão expirou. Entre de novo." → fluxo 02 |

Enviar automaticamente ao completar 6 dígitos: **[Proposta]**.

## Passo a passo

1. Ao abrir a tela, `GET /sessao` traz `emailMascarado` e `csrf` (fluxo 02).
2. `POST /codigo` com o código. Resposta `Concluido` → navegar para o `retorno`; `TrocarSenha` → fluxo 05.
3. **Reenviar** só depois de 60 s → `POST /codigo/reenviar`. O código anterior deixa de valer. **[Definido na 003]** A resposta do `entrar` já traz `emailMascarado` e `reenvioEmSegundos: 60` para a tela montar a contagem sem chamar `GET /sessao`.

## Endpoints

### `POST https://login.tarsys.com.br/api/v1/autenticacao/codigo` **[Definido]**

Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`; `credentials: "include"` (precisa do cookie `tarsys.sessao` parcial).

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `codigo` | string | sim | Exatamente 6 dígitos (`^[0-9]{6}$`). Mandar como string (pode começar com zero) | `"048392"` |

```json
{ "codigo": "048392" }
```

Resposta 200: `{ "etapa": "Concluido" }` ou `{ "etapa": "TrocarSenha" }`. A sessão passa a ser completa (`Concluido`).

### `POST https://login.tarsys.com.br/api/v1/autenticacao/codigo/reenviar` **[Definido]**

Headers: `X-CSRF-TOKEN`; corpo vazio. Resposta **202** sem corpo.

## Erros e o que a tela faz

| `code` | HTTP | Quando | Tela |
|---|---|---|---|
| `CODIGO_INVALIDO` | 401 | Código errado ou vencido (a API não diz quantas tentativas restam) | Estado `codigo-invalido`. Depois da 5ª, a sessão parcial acaba: a próxima chamada responde `NAO_AUTORIZADO` |
| `MUITAS_TENTATIVAS` | 429 | `reenviar` antes de 60 s; limite por IP | Manter **Reenviar** desabilitado pelo `Retry-After` |
| `NAO_AUTORIZADO` | 401 | Sem sessão parcial na etapa do código: vencida, encerrada, ou as 5 tentativas acabaram | Estado `sessao-expirada` |
| `ENVIO_EMAIL_FALHOU` | 422 | O servidor de e-mail recusou o envio (no `entrar` ou no `reenviar`) | "Não conseguimos enviar o código agora. Tente de novo em instantes." |
| `VALIDACAO` | 400 | Código fora do formato; CSRF ausente | Mensagem no campo |

```json
{
  "type": "https://tarsys.com.br/erros/CODIGO_INVALIDO",
  "title": "Código inválido",
  "status": 401,
  "instance": "/api/v1/autenticacao/codigo",
  "code": "CODIGO_INVALIDO",
  "correlationId": "req-55aa"
}
```

## Sessão e tempos

| Regra | Valor | Situação |
|---|---|---|
| Validade do código | `auth.codigoEmail.validadeMinutos` = 10 min | Definido |
| Tentativas por código | 5; depois, a sessão parcial acaba e a pessoa entra de novo | Definido |
| Reenvio liberado após | 60 s | Definido |
| Código anterior ao reenviar | Deixa de valer | Definido |

## Situação

**Definido e implementado na 003** (fase 4): código de 6 dígitos por e-mail na hora (o código nunca vai no assunto), validade `auth.codigoEmail.validadeMinutos`, 5 tentativas com a sessão parcial encerrada depois, reenvio só após 60 s (`429` com `Retry-After`), `emailMascarado` no `entrar` e no `GET /sessao`, `amr = ["pwd","otp"]` no token.

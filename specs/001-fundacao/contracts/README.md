# Contratos da feature 001

A 001 não tem endpoint de negócio nem fluxo para o front. Os contratos dela são:

| Contrato | Arquivo | Quem usa |
|---|---|---|
| Health checks | [health.openapi.yaml](health.openapi.yaml) | Proxy, Docker, monitoramento |
| Formato de erro (ProblemDetails) | [`docs/front/00-referencia-comum.md` §5](../../../docs/front/00-referencia-comum.md#5-formato-de-erro-problemdetails) e [`docs/contratos/erros.md`](../../../docs/contratos/erros.md) | Todos os endpoints a partir da 002 |
| Transporte de webhook (headers, HMAC, retentativa) | [`crm-server/docs/contratos/webhooks.md`](<../../../../../Tarsys CRM/crm-server/docs/contratos/webhooks.md>) (ADR-0012) | CRM e Bot, a partir da 004 |
| Mensagem de e-mail na fila | [outbox-email.md](outbox-email.md) | Uso interno (worker) |

## Header de correlação

| Header | Direção | Regra |
|---|---|---|
| `X-Correlation-Id` | entrada (opcional) e saída (sempre) | Até 64 caracteres `[A-Za-z0-9._-]`. Valor inválido ou ausente → o Backoffice gera um novo. Volta no response, vai para o log, a auditoria e o header do webhook |

## Códigos de erro usados na 001

`VALIDACAO` (400), `ERRO_INTERNO` (500) e `PARAMETRO_FORA_DA_FAIXA` (422, no `Result` do caso de uso `DefinirValorParametro`, ainda sem endpoint). Todos já estão no catálogo.

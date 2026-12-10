# Contratos do Backoffice

O Backoffice é dono dos contratos que o CRM e o TarsysBot consomem (Art. VII). Eles mudam **no mesmo PR** que o código, e toda mudança avisa os repositórios consumidores.

## O que é canônico aqui

| Contrato | Arquivo | Consumidor |
|---|---|---|
| Claims do access token, audiências, escopos e clientes OIDC | [token.md](token.md) | CRM, Bot, fronts |
| Configuração da empresa por produto (`GET /api/v1/tenants/{tenantId}/configuracao`) | [configuracao.v1.schema.json](configuracao.v1.schema.json) · [exemplo](exemplos/configuracao.v1.json) | CRM, Bot |
| Eventos emitidos pelo Backoffice | [eventos/](eventos/README.md) | CRM, Bot |
| Códigos de erro próprios do Backoffice | [erros.md](erros.md) | Fronts, integradores |
| Aviso de entrada do Mercado Pago (`POST /api/v1/integracao/mercadopago/avisos`, formato do Mercado Pago, assinatura HMAC) | [spec 008](../../specs/008-cobranca-e-gateway/contracts/aviso-mercadopago.md) | Mercado Pago |

**[Proposta]** Quem emite é dono: os schemas dos eventos do Backoffice e o da configuração são canônicos **neste** repositório. As cópias em `crm-server` e `tarsysbot-server` são sincronizadas a partir daqui.

## Endpoint de configuração

`GET /api/v1/tenants/{tenantId}/configuracao?produto=CRM|TARSYSBOT`

- Autenticação: client credentials do produto (`crm-api` ou `bot-api`), escopo `backoffice.configuracao` ([token.md](token.md)). Cada credencial só lê o próprio produto (`crm-api` com `produto=TARSYSBOT` → 403 `PROIBIDO`). **[Proposta]**
- 200 com o corpo do [schema](configuracao.v1.schema.json) e header `ETag` igual a `versao`. Com `If-None-Match` igual → 304 sem corpo.
- Empresa inexistente ou sem licença do produto → 404 `NAO_ENCONTRADO`. Licença cancelada **não** é 404: a configuração vem com `licenca.status = Cancelada`.
- `modulos`: os efetivos da empresa no produto: os do plano da licença, mais as exceções ligadas, menos as desligadas, sempre com o `*.CORE`. `limites`: os efetivos (sobrescrita da licença por cima do plano); chave ausente = sem limite. `parametros[].valor`: resolvido em Empresa → Plano → Sistema. `licenca.plano`: o **código** do plano do catálogo. **[Definido na 007]** ([exemplo com plano](exemplos/configuracao.com-plano.json))
- Antes da 007, todos os módulos vinham ligados e `limites` vazio (spec 004, FR-006, [Lucas, 03/12]). A migração da 007 mantém isso para as licenças antigas: cada uma ganhou um plano legado com todos os módulos e sem limites.
- O caminho usa `tenants` porque é o contrato já publicado no CRM (ADR-0003 do CRM). O produto mantém cache de 5 min e snapshot persistido, e continua com o último snapshot se o Backoffice cair.

## O que segue o CRM (ADR-0012)

Como decidido na [ADR-0012](../adr/0012-segue-os-padroes-do-crm.md), estes contratos são os do `crm-server` e não são copiados:

- **Transporte por webhook** (headers, assinatura HMAC, retentativa, idempotência): [`crm-server/docs/contratos/webhooks.md`](<../../../../Tarsys CRM/crm-server/docs/contratos/webhooks.md>). Ele já vale para todos os emissores, inclusive o Backoffice.
- **Envelope dos eventos e regras de versionamento:** [`crm-server/docs/contratos/eventos/README.md`](<../../../../Tarsys CRM/crm-server/docs/contratos/eventos/README.md>).
- **Formato do ProblemDetails e códigos comuns** (`VALIDACAO`, `NAO_AUTORIZADO`, `NAO_ENCONTRADO` etc.): [`crm-server/docs/contratos/erros.md`](<../../../../Tarsys CRM/crm-server/docs/contratos/erros.md>).

## Pendências nos outros repositórios

Registradas aqui; nada foi alterado lá.

- **`crm-server`:**
  - Trocar `TenantProvisionado.v1` por `v2` (a v1 fica marcada como descontinuada) e acrescentar `AcessoRevogado.v1` em `docs/contratos/eventos/`.
  - Atualizar a descrição de `ConfiguracaoTenantAlterada` v1: agora também dispara quando mudam unidades ou dados da empresa.
  - Acrescentar ao catálogo de erros os códigos do Backoffice que o front pode receber ([erros.md](erros.md)).
- **`tarsysbot-server`:** os mesmos eventos e o schema de configuração.
- **Spec 007 (CRM e Bot)** — sem mudança de forma no schema nem nos eventos, só de conteúdo:
  - Tratar `modulos` como a lista real (deixou de ser "todos ligados"): esconder ou bloquear o que não está na lista.
  - Aplicar `MaxInstancias` e `MaxMensagensMes` (o Backoffice só aplica `MaxUsuarios` e `MaxUnidades`).
  - Ler os parâmetros `crm.*` e `bot.*` que o staff cadastrar; combinar as chaves com a Tarsys antes.
  - `licenca.plano` agora é o código do catálogo (ex.: `BOT_INICIAL`), não um texto livre.

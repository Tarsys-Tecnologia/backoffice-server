# Eventos emitidos pelo Backoffice

Contrato canônico dos eventos que o Backoffice emite (Art. VII). O envelope (`eventId`, `eventType`, `version`, `occurredAt`, `tenantId`, `correlationId`), as regras de versionamento e o transporte seguem o CRM ([ADR-0012](../../adr/0012-segue-os-padroes-do-crm.md)):

- Envelope e versionamento: [`crm-server/docs/contratos/eventos/README.md`](<../../../../../Tarsys CRM/crm-server/docs/contratos/eventos/README.md>)
- Transporte por webhook com HMAC: [`crm-server/docs/contratos/webhooks.md`](<../../../../../Tarsys CRM/crm-server/docs/contratos/webhooks.md>)

Os exemplos em [`exemplos/`](exemplos/) precisam validar contra o schema correspondente. O emissor tem teste de contrato: o payload serializado valida contra o schema da versão.

## Catálogo

| Evento | Versão | Consumidor | Quando | Efeito no produto | Schema |
|---|---|---|---|---|---|
| `TenantProvisionado` | 2 | CRM, Bot | Produto provisionado para a empresa (um evento por produto) | Cria o tenant local com o id da empresa, o código, o fuso, as unidades e as listas padrão. **Não cria usuário** | [schema](TenantProvisionado.v2.schema.json) · [exemplo](exemplos/TenantProvisionado.v2.json) |
| `ConfiguracaoTenantAlterada` | 1 | CRM, Bot | Licença, módulos, limites, parâmetros, unidades ou dados da empresa mudaram, inclusive empresa desativada | Invalida o cache e relê a configuração | [schema](ConfiguracaoTenantAlterada.v1.schema.json) · [exemplo](exemplos/ConfiguracaoTenantAlterada.v1.json) |
| `AcessoRevogado` | 1 | CRM, Bot (os que o acesso tinha liberados) | Acesso desativado ou alterado, senha trocada ou redefinida | Recusa tokens do `acessoId` com `iat < revogadoEm` | [schema](AcessoRevogado.v1.schema.json) · [exemplo](exemplos/AcessoRevogado.v1.json) |

### Descontinuado

- `TenantProvisionado` **v1** (com o bloco `admin`, schema em `crm-server`): substituído pela v2, porque o administrador agora nasce no Backoffice. Nenhum produto chegou a implementar a v1, então ela não é publicada em paralelo. **[Proposta]**

## Mudanças da v1 para a v2 de `TenantProvisionado`

- Sai o bloco `admin`.
- O bloco `tenant { nome }` passa a se chamar `empresa { codigo, nome, fusoHorario }`, como na [configuração](../configuracao.v1.schema.json). **[Proposta]**
- Entram `unidades[]` (com os mesmos ids que o produto vai usar) e `licenca.validaDe`. `licenca.validaAte` pode ser `null` (sem data de fim).

## Detalhes de `AcessoRevogado`

- `revogadoEm` vem **truncado para o segundo** (`2026-12-06T14:30:12Z`), porque `iat` não tem fração. O produto recusa `iat < revogadoEm`: um token emitido no mesmo segundo da revogação é aceito, e é o token novo da pessoa.
- O produto guarda `acessoId → revogadoEm` em memória e no banco. A entrada pode ser apagada depois de `revogadoEm + validade máxima do access token` (15 min).
- `motivo` serve para log e suporte; o produto trata todos do mesmo jeito.
- Empresa desativada **não** gera um evento por acesso: vai `ConfiguracaoTenantAlterada`, e a configuração traz `empresa.ativa = false`.

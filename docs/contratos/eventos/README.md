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


## Quem emite, quando e para quem (spec 004)

Todo evento é gravado na outbox na mesma transação da operação que o causou, um por produto de destino, e entregue pelo worker (assinatura, retentativas, `Falhou`). Operação recusada não grava evento (FR-007). O destino de cada produto vem de `Outbox:Destinos:<produto>` (configuração de ambiente, FR-017).

| Operação (quem emite) | Evento | Para quem |
|---|---|---|
| Staff registra licença `Trial` ou `Ativa` (`POST /api/v1/empresas/{id}/licencas`) | `TenantProvisionado` v2 | O produto da licença |
| Staff reenvia o provisionamento (`POST /api/v1/empresas/{id}/produtos/{produto}/provisionar`), com licença `Trial`/`Ativa` e empresa ativa | `TenantProvisionado` v2 (com os dados atuais) | O produto da rota |
| Staff edita a empresa, desativa ou reativa (`PUT /api/v1/empresas/{id}`, `POST .../desativar`, `.../reativar`) | `ConfiguracaoTenantAlterada` v1 | Cada produto com licença não cancelada |
| Staff cria, edita, desativa ou reativa uma unidade | `ConfiguracaoTenantAlterada` v1 | Cada produto com licença não cancelada |
| Staff edita a licença ou muda a situação dela (inclusive cancelada) | `ConfiguracaoTenantAlterada` v1 | Só o produto da licença |
| O valor de um parâmetro de módulo de produto (`CRM.*`, `BOT.*`) muda (regra pronta no caso de uso; a API de parâmetros de produto vem com o primeiro parâmetro de produto) | `ConfiguracaoTenantAlterada` v1 | O produto do módulo, se licenciado |
| Staff desativa um acesso | `AcessoRevogado` v1, `motivo = Desativado` | Cada produto que o acesso tinha liberado |
| Staff altera cargo, unidades ou produtos de um acesso | `AcessoRevogado` v1, `motivo = Alterado` | Cada produto que o acesso tinha liberado **antes** da mudança |
| Senha provisória (staff), senha redefinida ou trocada (pessoa) | `AcessoRevogado` v1, `motivo = SenhaAlterada` | Cada produto que o acesso tinha liberado |
| Sessão de suporte encerrada antes do prazo (qualquer staff, ou revogação do acesso do staff) **[006]** | `AcessoRevogado` v1, `motivo = SuporteEncerrado`, `tenantId` = empresa cliente, `acessoId` = staff | Só o produto da sessão de suporte |

Registrar a licença não gera `ConfiguracaoTenantAlterada` (gera o `TenantProvisionado`). Sair, fim de sessão, ocioso, reuso de refresh token e empresa desativada não geram `AcessoRevogado`.

## Descontinuado

- `TenantProvisionado` **v1** (com o bloco `admin`, schema em `crm-server`): substituído pela v2, porque o administrador agora nasce no Backoffice. Nenhum produto chegou a implementar a v1, então ela não é publicada em paralelo (spec 004, FR-013).

## Mudanças da v1 para a v2 de `TenantProvisionado`

- Sai o bloco `admin`.
- O bloco `tenant { nome }` passa a se chamar `empresa { codigo, nome, fusoHorario }`, como na [configuração](../configuracao.v1.schema.json). **[Proposta]**
- Entram `unidades[]` (com os mesmos ids que o produto vai usar) e `licenca.validaDe`. `licenca.validaAte` pode ser `null` (sem data de fim).

## Detalhes de `AcessoRevogado`

- `revogadoEm` vem **truncado para o segundo** (`2026-12-06T14:30:12Z`), porque `iat` não tem fração. O produto recusa `iat < revogadoEm`: um token emitido no mesmo segundo da revogação é aceito, e é o token novo da pessoa.
- O produto guarda `acessoId → revogadoEm` em memória e no banco. A entrada pode ser apagada depois de `revogadoEm + validade máxima do access token` (15 min).
- `motivo` serve para log e suporte; o produto trata todos do mesmo jeito.
- Empresa desativada **não** gera um evento por acesso: vai `ConfiguracaoTenantAlterada`, e a configuração traz `empresa.ativa = false`.

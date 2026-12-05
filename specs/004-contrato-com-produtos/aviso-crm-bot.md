# Aviso aos repositórios do CRM e do Bot (contrato com os produtos, spec 004)

Texto para levar ao `crm-server`, ao `crm-web` e aos repositórios do Bot, **com o OK do Lucas** (nada foi enviado a outros repositórios). Continua o [aviso da 003](../003-login-unico/aviso-crm-bot.md). Os contratos canônicos estão neste repositório: [`docs/contratos/README.md`](../../docs/contratos/README.md) (configuração), [`docs/contratos/eventos/`](../../docs/contratos/eventos/README.md) (eventos) e [`docs/contratos/token.md`](../../docs/contratos/token.md) (token). As cópias nos repositórios dos produtos são sincronizadas a partir daqui.

## O que mudou

O Backoffice passou a ser a fonte da configuração de cada empresa por produto e avisa o produto por webhook quando algo muda: empresa provisionada, configuração alterada e acesso revogado. Com o `AcessoRevogado`, a janela em que um access token antigo ainda vale cai de até 10 min (validade do token) para até 1 min (SC-002).

## 1. Configuração (`crm-server`, servidor do Bot)

`GET /api/v1/tenants/{tenantId}/configuracao?produto=CRM` (o Bot usa `produto=TARSYSBOT`).

- **Token:** o de serviço da 003 (`client_credentials` com `crm-api` ou `bot-api`, `scope=backoffice.configuracao`). Cada cliente só lê o próprio produto: `crm-api` pedindo `TARSYSBOT` → 403 `PROIBIDO`. Sem token → 401; token de pessoa → 403.
- **Corpo:** [`configuracao.v1.schema.json`](../../docs/contratos/configuracao.v1.schema.json) ([exemplo](../../docs/contratos/exemplos/configuracao.v1.json)): `empresa { codigo, nome, fusoHorario, ativa }`, `licenca { status, plano, validaDe, validaAte }`, `modulos`, `limites`, `parametros`, `unidades` (todas, ativas e desativadas, com `ativa`).
- **Cache:** a resposta traz `ETag` igual a `versao`. Releia com `If-None-Match`; sem mudança → 304 sem corpo. Guarde um snapshot persistido e continue com ele se o Backoffice estiver fora.
- **404 `NAO_ENCONTRADO`:** empresa inexistente ou sem nenhuma licença do produto. Licença cancelada **não** é 404: vem com `licenca.status = Cancelada`.
- **`empresa.ativa = false`:** a empresa foi desativada pelo staff. O produto recusa toda requisição do tenant (401 `NAO_AUTORIZADO`). O Backoffice já recusa login e renovação dessa empresa.
- **Licença:** `Suspensa` ou vencida (`validaAte` no passado) → o produto aplica somente leitura; `Cancelada` → o Backoffice não emite nem renova token para o produto.

### Módulos e limites [Lucas, 03/12]

- **Catálogo fixo**, gravado pela migração, todos ligados para qualquer licença enquanto não houver catálogo de planos:
  - CRM: `CRM.CORE`, `CRM.VENDA_RAPIDA`, `CRM.IMPORTACAO`, `CRM.FUNIL`, `CRM.INTERACOES` (conforme `crm-server/docs/arquitetura/02-modulos.md`).
  - Bot: `BOT.CORE`, `BOT.ATENDIMENTO`, `BOT.AUTOMACOES`, `BOT.CAMPANHAS`, `BOT.FLUXOS`.
- **`limites` vazio = sem limite.** Uma chave ausente significa "sem limite para ela". Hoje o objeto vem sempre vazio; quando o catálogo de planos existir, as chaves (ex.: `MaxUsuarios`, `MaxUnidades`) passam a aparecer sem mudar a versão do schema.
- **`parametros`:** os parâmetros cujo módulo é do produto, com o valor resolvido e `escoposPermitidos`. Hoje a lista vem vazia (nenhum parâmetro de produto ainda).

## 2. Eventos (webhook)

Transporte e assinatura iguais aos do CRM ([`webhooks.md`](<../../../../Tarsys CRM/crm-server/docs/contratos/webhooks.md>)): `POST` na URL do produto com `X-Tarsys-Event-Id`, `X-Tarsys-Event-Type`, `X-Tarsys-Timestamp`, `X-Tarsys-Signature` (HMAC-SHA256 com o segredo do destino) e `X-Correlation-Id`. Responda 2xx depressa e trate pelo `eventId` (pode chegar repetido). 4xx que não seja 408/429 marca o evento como `Falhou` na hora; o staff pode reenviar depois, **com o mesmo `eventId`**. 408, 429, 5xx, timeout e falha de rede tentam de novo depois de 1 min, 5 min, 15 min, 1 h e 6 h; esgotadas as tentativas, o evento vai a `Falhou`.

| Evento | Quando | O que o produto faz |
|---|---|---|
| [`TenantProvisionado` v2](../../docs/contratos/eventos/TenantProvisionado.v2.schema.json) | Staff registra a licença `Trial` ou `Ativa` do produto; ou o staff reenvia o provisionamento (empresa do piloto, evento perdido) | Cria o tenant local com o id da empresa, código, fuso, unidades (mesmos ids) e módulos. **Idempotente:** pode chegar de novo para um tenant que já existe (atualiza, não duplica). **Não cria usuário** |
| [`ConfiguracaoTenantAlterada` v1](../../docs/contratos/eventos/ConfiguracaoTenantAlterada.v1.schema.json) | Dados da empresa, unidade (criada, alterada, desativada, reativada), licença do produto (alterada, suspensa, cancelada), parâmetro de um módulo do produto, empresa desativada ou reativada | Invalida o cache e relê a configuração |
| [`AcessoRevogado` v1](../../docs/contratos/eventos/AcessoRevogado.v1.schema.json) | Acesso desativado (`Desativado`); cargo, unidades ou produtos alterados (`Alterado`); senha provisória, redefinida ou trocada (`SenhaAlterada`). Vai para cada produto que o acesso tinha liberado **antes** da mudança | Aplica a regra da §7.5 (abaixo) |

- **`TenantProvisionado` v1 está descontinuado** (tinha o bloco `admin`). Nenhum produto chegou a implementá-lo; só a v2 é emitida.
- **Não geram `AcessoRevogado`:** sair, fim de sessão, ocioso, reuso de refresh token (o access token vale até vencer, como antes) e empresa desativada (vai `ConfiguracaoTenantAlterada` com `empresa.ativa = false`).

## 3. Regra da §7.5 (servidor de cada produto)

1. Ao receber `AcessoRevogado`, guarde `acessoId → revogadoEm`, em memória e no banco (para sobreviver a reinício). Se já houver uma entrada, fique com o `revogadoEm` maior.
2. Em toda requisição autenticada, se houver entrada para o `sub` do token e **`iat < revogadoEm`**, responda 401 `NAO_AUTORIZADO`.
3. A comparação é **em segundos**: `revogadoEm` vem truncado para o segundo (`2026-12-06T14:30:12Z`), como o `iat`. Um token emitido no mesmo segundo da revogação é aceito: é o token novo da pessoa (o Backoffice garante que todo token emitido depois da revogação tem `iat >= revogadoEm`).
4. A entrada pode ser apagada depois de `revogadoEm + 15 min` (validade máxima do access token).
5. `motivo` serve para log e suporte; trate todos do mesmo jeito.

O Backoffice testa esta regra com um validador de referência (`tests/.../Infra/ValidadorTokenProduto.cs`), que pode servir de modelo.

## 4. Destinos e segredos

- **No Backoffice**, o destino de cada produto vem de configuração de ambiente, nunca do repositório nem do banco: `Outbox__Destinos__CRM__Url`, `Outbox__Destinos__CRM__Segredo` e, durante uma troca de segredo, `Outbox__Destinos__CRM__SegredoAnterior`; idem `Outbox__Destinos__TARSYSBOT__*`. Sem destino configurado, os eventos ficam pendentes e saem quando o destino for configurado.
- **No produto**, o mesmo segredo fica numa variável de ambiente do servidor. Na troca: o produto passa a aceitar o novo e o antigo; o Backoffice passa a assinar com o novo; depois o produto remove o antigo.
- O segredo é gerado por quem configura os dois lados (40+ caracteres aleatórios) e passado fora de chat ou e-mail aberto.

## 5. Para o front (`crm-web`, front do Bot)

Nada muda no fluxo de login. Uma requisição recusada com 401 depois de uma revogação segue o fluxo de [`docs/front/07`](../../docs/front/07-renovacao-do-token-e-sessao.md): tentar renovar uma vez; se a renovação devolver `invalid_grant`, mandar para o login.

## O que ainda é proposta

Planos, módulos por plano e limites (feature de catálogo); API de parâmetros de produto do staff (feature que criar o primeiro parâmetro de produto); credencial de integração por empresa e modo suporte (006).

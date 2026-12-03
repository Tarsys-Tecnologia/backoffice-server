# Feature Specification: Contrato com os produtos

**Feature Branch**: `004-contrato-com-produtos`

**Created**: 2026-12-03

**Status**: Aprovada no G1 em 2026-12-03 (Lucas)

**Input**: User description: "Feature 004 do roadmap (docs/produto/roadmap-features.md): contrato com os produtos (CRM e Bot). Entra: GET /api/v1/tenants/{tenantId}/configuracao?produto= com ETag e o schema docs/contratos/configuracao.v1.schema.json (visão §9.1), lido pelo crm-api/bot-api com o token de serviço da 003 (escopo backoffice.configuracao); provisionamento por produto e TenantProvisionado v2 (v1 descontinuada); ConfiguracaoTenantAlterada em toda mudança de empresa, unidade, licença ou parâmetro; AcessoRevogado v1 e revogação dos refresh tokens em desativação e alteração de acesso (§7.5); empresa desativada e licença cancelada (§7.5); DestinoWebhook por produto; reenvio manual de eventos e e-mails Falhou por endpoint do staff; testes de contrato dos três eventos e da configuração. Pronto quando: um receptor de teste no formato do CRM recebe TenantProvisionado v2, lê a configuração, recebe AcessoRevogado ao desativar um acesso, e um token emitido antes de revogadoEm é recusado pela regra da §7.5."

Legenda: **[Lucas]** = decidido pelo Lucas. **[Proposta]** = decisão do Claude, aceita até ser contestada. **[Builder]** = a critério de quem implementa.

## Contexto

Com o login único pronto (003), os produtos já sabem **quem** é a pessoa, mas ainda não sabem **o que a empresa pode usar** nem ficam sabendo **na hora** quando algo muda. Esta feature fecha o contrato entre o Backoffice e os produtos (CRM e TarsysBot):

1. **Configuração da empresa por produto**: o serviço do CRM (`crm-api`) e o do Bot (`bot-api`) leem, com o token de serviço da 003, a configuração da empresa para o seu produto (empresa, licença, módulos, limites, parâmetros, unidades), no formato do schema `docs/contratos/configuracao.v1.schema.json`, com `ETag` para não baixar de novo o que não mudou.
2. **Eventos**: o Backoffice avisa os produtos por webhook assinado (outbox da 001, mesmo transporte do CRM) quando a empresa é provisionada num produto (`TenantProvisionado` v2), quando a configuração muda (`ConfiguracaoTenantAlterada` v1) e quando um acesso é revogado (`AcessoRevogado` v1), fechando a janela de até 10 min do token curto (visão §7.5).
3. **Empresa desativada e licença cancelada**: o staff passa a desativar e reativar a empresa; desativar derruba todas as sessões e o produto recusa o tenant.
4. **Operação**: o staff vê os eventos e e-mails que falharam de vez e manda reenviar (decidido na clarify da 001).

Quem usa: os serviços do CRM e do Bot (leitura da configuração e recepção dos eventos), o staff da Tarsys (desativar empresa, reprovisionar, reenviar o que falhou) e, indiretamente, as pessoas das empresas (que perdem o acesso no produto em segundos, e não em até 10 min).

## Clarifications

### Session 2026-12-03

Decisões já tomadas em documentos aprovados e só aplicadas aqui:

- Revogação imediata: ao desativar ou alterar um acesso, revogar os refresh tokens e gravar `AcessoRevogado { tenantId, acessoId, revogadoEm, motivo }`; o produto recusa todo token do `sub` com `iat < revogadoEm`, comparação em segundos inteiros (`revogadoEm` truncado). [Lucas, 26/11 — visão §7.5]
- Empresa desativada não gera `AcessoRevogado` por acesso: revoga todas as sessões, manda `ConfiguracaoTenantAlterada` e a configuração passa a dizer `empresa.ativa = false`. Licença cancelada: renovação recusada para aquele produto; suspensa ou vencida: somente leitura no produto. [Lucas, 26/11 — visão §7.5]
- Reenvio manual de eventos e e-mails `Falhou` por endpoint do staff entra na 004. [Lucas — clarify da 001, FR-011a]
- `TenantProvisionado` v2 sem o bloco `admin`, com `codigo`, `fusoHorario` e `unidades[]`; v1 descontinuada antes de ter consumidor. [Proposta — visão §9.2]

- Q1: Quando a empresa é provisionada num produto? → A: Automaticamente, ao registrar a licença do produto (a primeira não cancelada), mais o "Reenviar provisionamento" do staff (`POST /api/v1/empresas/{id}/produtos/{produto}/provisionar`), idempotente no produto, para a empresa do piloto já cadastrada e para evento perdido. [Lucas, 03/12] (FR-008, FR-009)
- Q2: Módulos e limites antes do catálogo de planos? → A: Catálogo fixo de módulos por produto, gravado pela migração (CRM conforme `crm-server/docs/arquitetura/02-modulos.md`; Bot: `BOT.CORE`, `BOT.ATENDIMENTO`, `BOT.AUTOMACOES`, `BOT.CAMPANHAS`, `BOT.FLUXOS`), todos ligados para toda licença; `limites` vazio = sem limite. Planos, módulos por plano, exceções por empresa e limites ficam para uma feature de catálogo. [Lucas, 03/12] (FR-006)
- Q3: Onde fica o destino de webhook de cada produto? → A: Continua em configuração de ambiente, um por produto (`Outbox:Destinos:<produto>:Url/Segredo/SegredoAnterior`); a tabela `gestao.DestinoWebhook` da FR-013 da 001 deixa de existir. [Lucas, 03/12] (FR-017)
- Q4: Parâmetros dos produtos e API de parâmetros do staff? → A: A configuração devolve os parâmetros cujo módulo é do produto (lista vazia hoje) e a regra de evento fica escrita; a API de parâmetros do staff fica para a feature que criar o primeiro parâmetro de produto. [Lucas, 03/12] (FR-004, FR-010d)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - O CRM lê a configuração da empresa (Priority: P1)

O serviço do CRM pede um token de serviço (003) e lê a configuração da empresa para o CRM. Recebe empresa, licença, módulos, limites, parâmetros e unidades já resolvidos, guarda em cache e, nas leituras seguintes, manda o `ETag` que tem; se nada mudou, recebe 304 sem corpo.

**Why this priority**: sem a configuração o produto não sabe se a empresa está ativa, qual a licença nem quais unidades existem; é a base de tudo o que vem depois.

**Independent Test**: com uma empresa, duas unidades e licença `Trial` do CRM, pedir o token de serviço do `crm-api`, ler a configuração e validar o corpo contra `configuracao.v1.schema.json`; repetir com `If-None-Match` e receber 304.

**Acceptance Scenarios**:

1. **Given** uma empresa com licença do CRM não cancelada, **When** o `crm-api` lê `GET /api/v1/tenants/{empresaId}/configuracao?produto=CRM` com o token de serviço, **Then** recebe 200 com `ETag` e um corpo válido pelo schema, com `versao` igual ao `ETag`.
2. **Given** a mesma configuração sem mudança, **When** o `crm-api` lê de novo com `If-None-Match` igual ao `ETag` recebido, **Then** recebe 304 sem corpo.
3. **Given** uma mudança no nome da empresa, numa unidade ou na licença, **When** o `crm-api` lê com o `ETag` antigo, **Then** recebe 200 com o novo `ETag`.
4. **Given** o token de serviço do `bot-api`, **When** ele lê a configuração com `produto=CRM`, **Then** recebe 403 `PROIBIDO`; com `produto=TARSYSBOT` recebe 200.
5. **Given** uma empresa que nunca teve licença do produto, ou um `tenantId` inexistente, **When** o serviço lê a configuração, **Then** recebe 404 `NAO_ENCONTRADO`.
6. **Given** um token de pessoa (de um front), ou sem token, **When** alguém chama a configuração, **Then** recebe 403 ou 401, respectivamente.

---

### User Story 2 - O produto é avisado quando a empresa ganha o produto (Priority: P1)

O staff registra a licença do CRM de uma empresa. O CRM recebe `TenantProvisionado` v2 com o código, nome e fuso da empresa, as unidades e a licença, e cria o tenant local com o mesmo id. Se o CRM perdeu o evento, o staff reenvia o provisionamento. [Lucas, 03/12]

**Why this priority**: é o primeiro item do "Pronto quando" e o que o piloto precisa para existir dentro do CRM e do Bot.

**Independent Test**: com o receptor de teste no formato do CRM configurado como destino do CRM, registrar a licença e conferir que o receptor recebe o evento assinado, válido pelo schema `TenantProvisionado.v2`.

**Acceptance Scenarios**:

1. **Given** uma empresa sem licença do CRM, **When** o staff registra a licença do CRM (`Trial` ou `Ativa`), **Then** a outbox grava `TenantProvisionado` v2 para o destino do CRM na mesma transação, e o receptor recebe o evento com assinatura válida e corpo válido pelo schema.
2. **Given** uma empresa já provisionada no CRM, **When** o staff aciona **Reenviar provisionamento** para o CRM, **Then** um novo `TenantProvisionado` v2 (novo `eventId`, dados atuais) vai para o CRM, e a ação fica na auditoria.
3. **Given** uma empresa sem licença `Trial` ou `Ativa` do Bot (sem licença, suspensa ou cancelada), ou uma empresa desativada, **When** o staff aciona o reenvio para o Bot, **Then** recebe 422 `REGRA_NEGOCIO` e nada é gravado.
4. **Given** uma licença do Bot, **When** é registrada, **Then** só o destino do Bot recebe o evento; o CRM não recebe nada.

---

### User Story 3 - Acesso desativado perde o produto em segundos (Priority: P1)

O staff desativa o acesso de um colaborador (ou altera cargo, unidades ou produtos dele, ou gera senha provisória). Os refresh tokens dele são revogados (003) e os produtos que ele tinha liberados recebem `AcessoRevogado`. O produto passa a recusar o access token que o colaborador ainda tem, sem esperar ele vencer.

**Why this priority**: fecha a janela de até 10 min da 003 e é o "Pronto quando" da feature.

**Independent Test**: colaborador com CRM e Bot liberados pede token para o CRM; o staff o desativa; o receptor do CRM e o do Bot recebem `AcessoRevogado` com `revogadoEm` truncado para o segundo; o validador de referência (regra §7.5) recusa o token emitido antes de `revogadoEm`.

**Acceptance Scenarios**:

1. **Given** um colaborador ativo com CRM e Bot liberados e um token do CRM emitido, **When** o staff o desativa, **Then** a outbox grava um `AcessoRevogado` v1 para o CRM e um para o Bot, com `motivo = Desativado`, `acessoId`, `tenantId` e `revogadoEm` sem fração de segundo, na mesma transação da desativação.
2. **Given** o evento recebido, **When** o validador de referência aplica a regra §7.5 ao token emitido antes, **Then** o token é recusado (`iat < revogadoEm`); um token emitido no mesmo segundo de `revogadoEm` ou depois é aceito.
3. **Given** um acesso com só o CRM liberado, **When** é desativado, **Then** só o CRM recebe o evento.
4. **Given** o staff altera o cargo, as unidades ou os produtos de um acesso, **When** salva, **Then** vai `AcessoRevogado` com `motivo = Alterado` para os produtos que o acesso tinha liberados **antes** da alteração.
5. **Given** senha provisória gerada pelo staff, senha redefinida pelo "esqueci a senha" ou senha trocada pela pessoa, **When** a operação conclui, **Then** vai `AcessoRevogado` com `motivo = SenhaAlterada` para os produtos liberados do acesso. Na troca feita pela própria pessoa, a sessão em uso continua: o produto aberto recebe 401, renova uma vez e segue (fluxo `07`).
6. **Given** um acesso do staff da Tarsys (sem produtos de cliente), **When** é desativado, **Then** nenhum `AcessoRevogado` é gravado.

---

### User Story 4 - Mudou a empresa, o produto relê a configuração (Priority: P1)

Toda mudança que altera a configuração de um produto (dados da empresa, unidades, licença, parâmetros do produto) gera `ConfiguracaoTenantAlterada` para os produtos afetados. O produto invalida o cache e relê a configuração (com `ETag`).

**Why this priority**: sem o aviso, o produto só veria a mudança quando o cache de 5 min vencesse; desativar a empresa ou cancelar a licença precisa valer na hora.

**Independent Test**: com receptores do CRM e do Bot e licença dos dois, alterar o nome da empresa e conferir um evento para cada; suspender a licença do Bot e conferir um evento só para o Bot.

**Acceptance Scenarios**:

1. **Given** uma empresa com licença não cancelada do CRM e do Bot, **When** o staff altera os dados da empresa ou cria, altera, desativa ou reativa uma unidade, **Then** vai um `ConfiguracaoTenantAlterada` v1 para o CRM e um para o Bot.
2. **Given** a mesma empresa, **When** o staff altera, suspende, reativa, ativa ou cancela a licença do Bot, **Then** vai `ConfiguracaoTenantAlterada` só para o Bot, inclusive no cancelamento.
3. **Given** uma empresa só com licença cancelada do CRM, **When** os dados da empresa mudam, **Then** o CRM não recebe mais eventos.
4. **Given** uma operação recusada (validação, regra de negócio), **When** a transação não confirma, **Then** nenhum evento é gravado.

---

### User Story 5 - Staff desativa e reativa a empresa (Priority: P1)

A empresa parou de pagar ou encerrou o contrato. O staff desativa a empresa: ninguém dela consegue mais entrar nem renovar o token, as sessões abertas caem e os produtos passam a recusar o tenant. Se voltar, o staff reativa e as pessoas entram de novo com os mesmos acessos.

**Why this priority**: é o "empresa desativada" da §7.5 e a única forma de cortar uma empresa inteira de uma vez.

**Independent Test**: empresa com dois acessos com sessão aberta; desativar; conferir renovação recusada para os dois, login recusado, configuração com `ativa = false` e `ConfiguracaoTenantAlterada` para cada produto licenciado; reativar e entrar de novo.

**Acceptance Scenarios**:

1. **Given** uma empresa ativa com sessões abertas, **When** o staff a desativa, **Then** a empresa fica `Desativada`, todas as sessões de login e refresh tokens dos acessos dela são revogados, cada produto com licença não cancelada recebe `ConfiguracaoTenantAlterada`, a configuração passa a ter `empresa.ativa = false`, e nenhum `AcessoRevogado` é gravado.
2. **Given** uma empresa desativada, **When** alguém dela tenta entrar ou renovar, **Then** recebe a recusa de sempre (login: `CREDENCIAIS_INVALIDAS`, 003; renovação: `invalid_grant`).
3. **Given** uma empresa desativada, **When** o staff a reativa, **Then** ela fica `Ativa`, os produtos recebem `ConfiguracaoTenantAlterada`, e as pessoas entram de novo (acessos, cargos e senhas inalterados).
4. **Given** uma empresa já desativada, **When** o staff manda desativar de novo, **Then** recebe 422 `REGRA_NEGOCIO` (o mesmo vale para reativar uma ativa).
5. **Given** uma empresa desativada, **When** o staff tenta registrar licença, criar unidade ou criar acesso nela, **Then** recebe 422 `REGRA_NEGOCIO`. Ler continua liberado.

---

### User Story 6 - Staff reenvia o que falhou (Priority: P2)

Um evento ou e-mail esgotou as tentativas e ficou `Falhou` (001). O staff vê a lista dos que falharam, com o tipo, o destino, a empresa, quantas tentativas e o último erro, corrige a causa (URL, segredo, SMTP) e manda reenviar um a um ou todos de um destino.

**Why this priority**: sem isso, um evento perdido exige mexer no banco; mas o produto ainda tem o cache, o snapshot e o reenvio de provisionamento para se recuperar, por isso P2.

**Independent Test**: com o receptor respondendo 400, gravar um evento e vê-lo ficar `Falhou`; listar; corrigir o receptor; reenviar; conferir `Entregue` com o mesmo `eventId`.

**Acceptance Scenarios**:

1. **Given** eventos e e-mails `Falhou`, **When** o staff lista os que falharam (filtro por destino, tipo e empresa, paginado), **Then** vê id, tipo, versão, destino, empresa, criado em, tentativas e último erro, **sem** o corpo do evento nem o conteúdo do e-mail.
2. **Given** um evento `Falhou`, **When** o staff manda reenviar, **Then** ele volta a `Pendente` com as tentativas zeradas e próxima tentativa imediata, mantém o mesmo `eventId` (o receptor deduplica), e a ação fica na auditoria.
3. **Given** vários `Falhou` do destino do CRM, **When** o staff manda reenviar todos daquele destino, **Then** todos voltam a `Pendente` e a resposta diz quantos.
4. **Given** um item que não está `Falhou` (pendente ou entregue), **When** o staff manda reenviar, **Then** recebe 422 `REGRA_NEGOCIO`.

---

### Edge Cases

- **Destino não configurado** para um produto: o evento fica `Pendente` com log de aviso, não vira `Falhou` (001). Quando o destino for configurado, sai.
- **Licença registrada para empresa desativada**: recusada (US5); por isso não há `TenantProvisionado` para empresa desativada.
- **Nova licença depois de cancelada**: gera `TenantProvisionado` de novo; o produto trata como idempotente pelo `tenantId` (já existe → atualiza e reativa). [Proposta]
- **Alteração de acesso que só tira um produto**: o produto retirado recebe `AcessoRevogado` (estava na lista de antes); o authorize da 003 já recusa novos tokens para ele.
- **Dois eventos no mesmo segundo** para o mesmo acesso: `revogadoEm` igual; o produto guarda o maior, sem efeito colateral.
- **Revogação de acesso de empresa desativada**: segue a regra normal (vai `AcessoRevogado`); é inofensivo, o tenant já está bloqueado.
- **`If-None-Match` com várias tags ou `*`**: 304 se alguma bater com a atual; `*` → 304 quando a configuração existe. [Builder]
- **Configuração de empresa só com licença cancelada**: 200 com `licenca.status = Cancelada` (o produto bloqueia tudo, ADR-0009 do CRM). Com várias canceladas, vale a mais recente.
- **Unidades desativadas** aparecem na configuração com `ativa = false` (o produto mantém o histórico ligado a elas).
- **Reenvio de e-mail com link vencido** (convite, redefinição): o reenvio manda o mesmo conteúdo; o link pode já estar vencido. A lista mostra o tipo e o "criado em" para o staff decidir; para convite, o certo é "reenviar convite" (003), que gera link novo.
- **Reenvio em massa sem itens**: 200 com quantidade 0.
- **Desativar a empresa TARSYS**: recusado (422), senão o staff perderia o próprio acesso.
- **Reprovisionar com licença suspensa**: recusado (422); o `TenantProvisionado` v2 só leva licença `Trial` ou `Ativa`. O produto já provisionado continua recebendo `ConfiguracaoTenantAlterada`.
- **Segredo do destino trocado**: o worker assina com o segredo atual; o receptor aceita o anterior durante a troca (001).

## Requirements *(mandatory)*

### Functional Requirements

**Configuração da empresa por produto**

- **FR-001**: O sistema MUST expor `GET /api/v1/tenants/{tenantId}/configuracao?produto={CRM|TARSYSBOT}` que devolve a configuração da empresa para o produto, válida pelo schema `docs/contratos/configuracao.v1.schema.json`. (visão §9.1)
- **FR-002**: O endpoint MUST aceitar só o token de serviço (`client_credentials`, 003) com o escopo `backoffice.configuracao`; o `crm-api` só lê `produto=CRM` e o `bot-api` só `produto=TARSYSBOT` (outro produto → 403 `PROIBIDO`). Sem token → 401; token de pessoa ou do staff → 403. [Proposta]
- **FR-003**: A resposta MUST trazer `ETag` (fraco) igual ao campo `versao`, que muda sempre que qualquer campo da configuração muda, exceto `geradoEm`. Com `If-None-Match` igual ao atual → 304 sem corpo. A forma de calcular é [Builder] (ex.: hash do conteúdo), desde que não dependa de relógio nem de ordem de leitura.
- **FR-004**: A configuração MUST conter: `empresa` (`codigo`, `nome`, `fusoHorario`, `ativa`); `licenca` (a não cancelada do produto; se só houver canceladas, a mais recente) com `status`, `plano`, `validaDe`, `validaAte`; `modulos` e `limites` conforme a [Lucas, 03/12]; `parametros` com o valor resolvido de cada definição cujo módulo é do produto, com `escoposPermitidos` [Lucas, 03/12]; `unidades` com todas as unidades, ativas e desativadas.
- **FR-005**: Empresa inexistente ou sem nenhuma licença do produto → 404 `NAO_ENCONTRADO`. [Proposta]
- **FR-006**: [Lucas, 03/12] O sistema MUST manter um catálogo fixo de módulos por produto, criado pela migração, e a configuração e o `TenantProvisionado` MUST listar todos os módulos do produto para qualquer licença; `limites` vai vazio, e o contrato MUST documentar que `limites` vazio ou sem uma chave significa "sem limite" para aquela chave.

**Eventos (outbox da 001, mesmo transporte do CRM)**

- **FR-007**: Todo evento desta feature MUST ser gravado na outbox na mesma transação da operação que o causou, um por produto de destino, e entregue pelo worker da 001 (assinatura, retentativas, `Falhou`). Operação recusada não grava evento.
- **FR-008**: Ao registrar a licença de um produto (`Trial` ou `Ativa`) para uma empresa, o sistema MUST gravar `TenantProvisionado` v2 para aquele produto, válido pelo schema `TenantProvisionado.v2`. [Lucas, 03/12]
- **FR-009**: O staff MUST poder reenviar o provisionamento de um produto para uma empresa (`POST /api/v1/empresas/{id}/produtos/{produto}/provisionar`): grava um novo `TenantProvisionado` v2 com os dados atuais, se houver licença `Trial` ou `Ativa` do produto (o schema v2 só aceita essas) e a empresa estiver ativa; senão 422 `REGRA_NEGOCIO`. Auditado. [Lucas, 03/12]
- **FR-010**: O sistema MUST gravar `ConfiguracaoTenantAlterada` v1 (`produto`, `alteradoEm`) quando: (a) os dados da empresa mudam, ela é desativada ou reativada → para cada produto com licença não cancelada; (b) uma unidade é criada, alterada, desativada ou reativada → idem; (c) uma licença é alterada ou muda de situação (inclusive cancelada) → só para o produto dela; (d) um valor de parâmetro de um módulo do produto muda → para os produtos afetados [Lucas, 03/12]. Registrar a licença não gera este evento (gera o `TenantProvisionado`).
- **FR-011**: Toda revogação de acesso que a 003 já faz MUST também gravar `AcessoRevogado` v1 para cada produto de cliente que o acesso tinha liberado no momento (antes da mudança), com `revogadoEm` truncado para o segundo e `motivo`: desativação → `Desativado`; alteração de cargo, unidades ou produtos → `Alterado`; senha provisória, senha redefinida ou senha trocada → `SenhaAlterada`. Revogação por saída (`sair`), fim de sessão, ocioso ou reuso de refresh token NÃO gera o evento. [Proposta, sobre a visão §7.5 e §9.2]
- **FR-012**: O `revogadoEm` do evento MUST ser o mesmo instante (truncado) a partir do qual o Backoffice deixou de aceitar os refresh tokens antigos, de modo que um token emitido depois da revogação tenha `iat >= revogadoEm`.
- **FR-013**: `TenantProvisionado` v1 MUST ser marcado como descontinuado em `docs/contratos/eventos/` (sem consumidor); a v2 é a única emitida.

**Empresa desativada e licença cancelada**

- **FR-014**: O staff MUST poder desativar e reativar a empresa (`POST /api/v1/empresas/{id}/desativar` e `/reativar`). Desativar: situação `Desativada`, revoga todas as sessões de login e refresh tokens dos acessos da empresa, grava `ConfiguracaoTenantAlterada` (FR-010a) e não grava `AcessoRevogado`. Reativar: situação `Ativa` e `ConfiguracaoTenantAlterada`; acessos, cargos e senhas ficam como estavam. Repetir a mesma ação → 422 `REGRA_NEGOCIO`. A empresa TARSYS (a do staff) não pode ser desativada (422). Auditado. (visão §7.5)
- **FR-015**: Com a empresa desativada, o login e a renovação são recusados (login com a resposta única da 003; renovação com `invalid_grant`), e o staff não pode registrar licença, criar unidade nem criar acesso nela (422 `REGRA_NEGOCIO`); ler continua liberado. [Proposta]
- **FR-016**: Com a licença do produto cancelada, a emissão e a renovação de token para aquele produto MUST ser recusadas (a 003 já recusa no authorize; esta feature garante também na renovação, com teste). Licença suspensa ou vencida não bloqueia token; o produto aplica somente leitura. (visão §7.5)

**Destinos e reenvio**

- **FR-017**: [Lucas, 03/12] O destino de cada produto (URL, segredo e segredo anterior) MUST continuar vindo de configuração de ambiente, um por produto; o segredo nunca no repositório nem no banco. A FR-013 da 001 (tabela `gestao.DestinoWebhook`) é substituída por esta.
- **FR-018**: O staff MUST poder listar os itens `Falhou` da outbox (eventos e e-mails), com filtro por destino, tipo e empresa, paginado, mostrando id, tipo, versão, destino, empresa, criado em, tentativas e último erro, sem o corpo nem o conteúdo do e-mail.
- **FR-019**: O staff MUST poder reenviar um item `Falhou` ou todos os `Falhou` de um destino: o item volta a `Pendente`, com tentativas zeradas, próxima tentativa imediata e o mesmo id (`eventId`). Item em outra situação → 422 `REGRA_NEGOCIO` (no reenvio individual). Auditado com a quantidade.

**Contrato e testes**

- **FR-020**: Testes de contrato MUST validar, contra os schemas de `docs/contratos/`, o corpo real de `TenantProvisionado` v2, `ConfiguracaoTenantAlterada` v1, `AcessoRevogado` v1 e da configuração, e conferir as rotas e métodos da API nova contra o contrato OpenAPI desta feature (como na 003, T075).
- **FR-021**: Um teste de ponta a ponta MUST provar o "Pronto quando": receptor no formato do CRM (verifica a assinatura) recebe `TenantProvisionado` v2, lê a configuração com o token de serviço, recebe `AcessoRevogado` ao desativar um acesso, e um validador de referência da regra §7.5 recusa o token emitido antes de `revogadoEm`.
- **FR-022**: Um texto de aviso aos repositórios do CRM e do Bot MUST ser escrito (como o `aviso-crm-bot.md` da 003), com a configuração, os três eventos, a regra §7.5 e o significado de `limites` vazio; nada é enviado a outros repositórios sem o OK do Lucas.

### Key Entities

- **Empresa** (`gestao`, já existe): ganha as ações desativar e reativar (a situação `Desativada` já existe).
- **Módulo do produto** (`gestao`, novo, [Lucas, 03/12]): código (`CRM.CORE`…), produto, nome. Catálogo fixo da migração; sem tela nesta feature.
- **OutboxMensagem** (`comum`, já existe): ganha a operação "reenviar" (de `Falhou` para `Pendente`). Nenhum campo novo previsto. [Builder]
- **Configuração do produto** (leitura, não é tabela): montada de empresa, licença, módulos, parâmetros e unidades.
- **Eventos**: `TenantProvisionado` v2, `ConfiguracaoTenantAlterada` v1, `AcessoRevogado` v1, nos schemas que já existem em `docs/contratos/eventos/`.

## Backoffice Tarsys — Impacto na plataforma *(mandatory)*

- **Feature do roadmap**: [004 — Contrato com os produtos](../../docs/produto/roadmap-features.md)
- **Módulo(s) afetado(s)**: Gestao (configuração, provisionamento, desativar empresa, eventos de configuração, catálogo de módulos); Identidade (eventos `AcessoRevogado` na revogação que já existe; revogar todas as sessões da empresa); Comum (reenvio da outbox). Leitura entre módulos pelas consultas internas da 003, sem FK entre schemas (ADR-0001).
- **Quem usa**: serviços do CRM e do Bot; staff Tarsys (painel interno).
- **Parâmetros novos**: nenhum.
- **Contratos com os produtos** (`docs/contratos/`): `configuracao.v1.schema.json` (fecha o significado de `limites` vazio e de `ativa`), `eventos/` (v2 do `TenantProvisionado`, v1 descontinuada; `ConfiguracaoTenantAlterada` v1; `AcessoRevogado` v1). Avisar CRM e Bot: **sim** (FR-022).
- **Impacto em outras empresas**: nenhum; cada evento e cada configuração carrega só uma empresa; o token de serviço não tem empresa, e o produto é limitado pelo cliente (FR-002).
- **Serve para todos os clientes e produtos?** Sim (Art. I).
- **Segurança e LGPD**: nenhum dado pessoal novo nos eventos (`AcessoRevogado` só leva ids); a lista de falhas não mostra corpo de evento nem conteúdo de e-mail; segredos dos destinos só em variável de ambiente; desativar empresa, reprovisionar e reenviar ficam na auditoria.

## Fluxos para o front *(mandatory)*

Painel interno do staff e fronts dos produtos. Os arquivos serão atualizados na implementação; esta tabela diz o que muda:

| Fluxo | Arquivo em `docs/front/` | Novo ou alterado | O que muda para o front |
|---|---|---|---|
| Renovação e sessão | `07-renovacao-do-token-e-sessao.md` | alterado | `AcessoRevogado` passa a existir: 401 no produto logo depois de desativação, alteração ou troca de senha; renovar **uma** vez; se falhar, sessão encerrada. Empresa desativada: 401 e a renovação falha |
| Staff: empresas | `10-staff-empresas.md` | alterado | Botões **Desativar empresa** (confirmação dizendo que todos saem na hora) e **Reativar**; ações de cadastro desabilitadas para empresa desativada; erro `REGRA_NEGOCIO` |
| Staff: licenças | `12-staff-licencas.md` | alterado | Ao registrar a licença o produto é avisado; botão **Reenviar provisionamento** por produto licenciado [Lucas, 03/12] |
| Staff: acessos | `13-staff-acessos.md` | alterado | Fecha o ponto **[Spec 004]**: desativar, alterar ou senha provisória tiram o acesso dos produtos em segundos |
| Staff: entregas com falha | `14-staff-entregas-com-falha.md` | novo | Lista de eventos e e-mails `Falhou` (filtros, paginação, último erro), reenviar um, reenviar todos de um destino |
| Índice | `README.md` | alterado | Inclui o `14` |

- **Detalhes ainda abertos para o front**: nenhum. Escolha de módulos e limites na licença fica para a feature de catálogo.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: O "Pronto quando" passa num teste automatizado de ponta a ponta (FR-021).
- **SC-002**: Depois da desativação de um acesso, o produto tem o `AcessoRevogado` em até 1 min nas condições normais (worker da 001 sem fila), contra até 10 min antes desta feature.
- **SC-003**: 100% dos eventos emitidos e das configurações devolvidas nos testes são válidos pelos schemas de `docs/contratos/`.
- **SC-004**: Uma leitura repetida da configuração sem mudança devolve 304 sem corpo; qualquer mudança que entra na configuração muda o `ETag` (teste por tipo de mudança).
- **SC-005**: Depois de desativar a empresa, nenhuma pessoa dela consegue renovar nem entrar, e cada produto licenciado recebe o aviso (teste).
- **SC-006**: Um evento `Falhou` volta a ser entregue pelo reenvio do staff, sem mexer no banco, com o mesmo `eventId`.
- **SC-007**: Nenhum serviço lê a configuração de produto que não é o seu (teste com os dois clientes).
- **SC-008**: Os fluxos `07`, `10`, `12`, `13` e `14` em `docs/front/` permitem ao front montar as telas sem consultar o código.

## Assumptions

- Base da 001 a 003 implementada e na `main` (outbox com transporte do CRM, e-mail, auditoria, empresas, unidades, licenças, login único, token de serviço com o escopo `backoffice.configuracao`, revogação central dos refresh tokens).
- Os schemas dos três eventos e da configuração já estão em `docs/contratos/` e só recebem ajustes de descrição (ex.: `limites` vazio); qualquer mudança de formato segue o Art. VII (só acrescentar).
- O CRM e o Bot ainda não implementaram a leitura nem os receptores; os testes usam um receptor de teste no formato do CRM e um validador de referência da regra §7.5. Nada é enviado aos outros repositórios sem o OK do Lucas.
- A regra §7.5 (`iat < revogadoEm` → 401) é aplicada pelos produtos; o Backoffice só publica o evento e garante o `revogadoEm` coerente (FR-012).
- Catálogo de planos, módulos por plano, exceções por empresa (`ModuloEmpresa`), limites e parâmetros de produto ficam para uma feature de catálogo, fora do roadmap atual.
- Nenhum pacote novo previsto; se o plano precisar de um, vai para aprovação do Lucas (Art. IX).

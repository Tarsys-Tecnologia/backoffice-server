# Feature Specification: Planos, módulos, exceções e parâmetros

**Feature Branch**: `007-planos-modulos-parametros`

**Created**: 2026-12-07

**Status**: Aprovada no G1 em 2026-12-07 (Lucas: "as sete recomendadas", Q1–Q7 A)

**Input**: User description: "Feature 007 do roadmap (docs/produto/roadmap-features.md): planos, módulos, exceções e parâmetros completos (visão §8.1, §8.2, §8.4). Entra: catálogo de planos por produto com módulos incluídos, limites padrão e valores padrão de parâmetros; licença ligada a um plano do catálogo, com limites que sobrescrevem os do plano; exceção de módulo por empresa (ModuloEmpresa); definições e valores de parâmetro dos produtos com a cascata Empresa → Plano → Sistema; limites MaxUsuarios (ao liberar produto) e MaxUnidades (ao criar unidade) aplicados no Backoffice, com 422 LIMITE_LICENCA_ATINGIDO e vagasTotal preenchido; configuração dos produtos com módulos, limites e parâmetros resolvidos e ConfiguracaoTenantAlterada a cada mudança. Preço, faixas comerciais e cobrança ficam na 008. Escrever em português, decisões marcadas [Lucas], [Proposta] ou [Builder], perguntas abertas numeradas com recomendação; seção de fluxos para o front."

Legenda: **[Lucas]** = decidido pelo Lucas. **[Proposta]** = decisão do Claude, aceita até ser contestada. **[Builder]** = a critério de quem implementa. **[Lucas, dd/mm, Qn]** = resposta do Lucas à pergunta n do G1.

## Contexto

Hoje a licença de uma empresa num produto diz só **se** a empresa usa o produto: o plano é um texto livre (spec 002), toda licença liga **todos** os módulos do produto (spec 004, FR-006), a configuração vai com `limites` vazio, nenhum limite é aplicado (`vagasTotal = null`, spec 005, FR-017) e os parâmetros só existem para o Backoffice (`auth.*`), sem API do staff (spec 001, FR-020).

Esta feature dá à licença o **o quê** e o **quanto**:

1. **Plano**: catálogo por produto, mantido pelo staff. Cada plano tem módulos incluídos, limites padrão (`MaxUsuarios`, `MaxUnidades`, `MaxInstancias`, `MaxMensagensMes`) e valores padrão de parâmetros. Preço e faixas comerciais **não** entram (visão §8.1, 008).
2. **Licença com plano**: a licença aponta para um plano do catálogo do mesmo produto e pode sobrescrever os limites dele (o "contrato negociado" do cliente).
3. **Exceção de módulo** (`ModuloEmpresa`): liga ou desliga um módulo para uma empresa, por cima do plano.
4. **Parâmetros dos produtos**: definições dos módulos `CRM.*` e `BOT.*`, com valor no nível Sistema (padrão), Plano e Empresa, resolvidos em cascata **Empresa → Plano → Sistema** (visão §8.2). O nível Unidade continua no CRM.
5. **Limites aplicados no Backoffice** (visão §8.4): `MaxUsuarios` ao liberar o produto para um acesso e `MaxUnidades` ao criar unidade, com 422 `LIMITE_LICENCA_ATINGIDO`. `MaxInstancias` e `MaxMensagensMes` só viajam na configuração: quem mede e aplica é o produto.

Quem usa: o staff da Tarsys (painel do staff). Quem é afetado: o Administrador e o Gerente do cliente (área "Minha empresa": passam a ver `vagasTotal` e a receber o 422) e os produtos (CRM e Bot), que leem módulos, limites e parâmetros pela configuração da 004.

**Ligação com a 008 (cobrança)**: a 007 monta o que a 008 cobra. O código do plano é o item vendido; a sobrescrita de limites e a exceção de módulo são onde caem os extras do modelo híbrido do Bot (número extra, módulo extra, usuários a mais, `docs/roadmap-specs.md` do Bot). A 008 acrescenta preço e faixas ao plano, a cobrança recorrente e o gateway, e a inadimplência vira **suspensão** da licença, que já existe (somente leitura no produto). Nada na 007 depende da 008.

## Clarifications

### Session 2026-12-07

Decisões já tomadas em documentos aprovados e só aplicadas aqui:

- Plano pertence a um produto e tem módulos incluídos, limites padrão e valores padrão de parâmetros; preço e faixas comerciais entram com a cobrança. [Proposta, do pacote — visão §8.1]
- Licença = Empresa + Produto + Plano, com limites que sobrescrevem os do plano; no máximo uma vigente por produto (já garantido desde a 002). [Proposta, do pacote — visão §8.1]
- `ModuloEmpresa` liga ou desliga um módulo para uma empresa, por cima do plano. [Proposta, do pacote — visão §8.1]
- Cascata de parâmetros Unidade → Empresa → Plano → Sistema; o Backoffice resolve Sistema, Plano e Empresa e manda o valor resolvido com os escopos permitidos; o nível Unidade fica no CRM. [Proposta — visão §8.2]
- `MaxUsuarios` é verificado ao liberar o produto para um acesso e `MaxUnidades` ao criar unidade (422 `LIMITE_LICENCA_ATINGIDO`); os demais limites são do produto. [Proposta — visão §8.4, código já no catálogo de erros]
- Limites só existem com planos, na 007; até aqui, sem limite. [Lucas, 01/12 — roadmap, specs 002 FR-019 e 005 FR-017]
- O usuário de suporte do staff não conta para `MaxUsuarios`. [Proposta — visão §7.6, spec 006]. No Backoffice isso já vale por construção: a sessão de suporte não cria acesso na empresa cliente.
- Licença suspensa ou vencida = somente leitura no produto; cancelada bloqueia. Os limites não mudam isso. [Proposta — visão §7.5, ADR-0009 do CRM]
- Parâmetros `auth.*` continuam só com os escopos Sistema e Empresa, e só o staff altera. [Lucas, 26/11 — visão §7.5]
- Não cobrar por contato cadastrado; o Bot mede números conectados, envios no mês, usuários e módulos ligados. [Lucas — roadmap do Bot]. Por isso não há `MaxContatos` no catálogo de limites.

Respostas do Lucas em 2026-12-07 ("as sete recomendadas"):

- Q1: Licenças que já existem (plano em texto livre)? → A: a migração cria um plano por produto e texto distinto, com todos os módulos e sem limites, e liga as licenças a ele; nada muda para o produto. [Lucas, 07/12] (FR-009, SC-004)
- Q2: Catálogo de limites? → A: fixo, `MaxUsuarios`, `MaxUnidades`, `MaxInstancias`, `MaxMensagensMes`. [Lucas, 07/12] (FR-002)
- Q3: Alterar um plano em uso? → A: vale na hora para todas as licenças do plano, com evento para cada empresa; sem versão de plano. [Lucas, 07/12] (FR-003)
- Q4: Limite baixado abaixo do uso atual? → A: aceita e não mexe em nada; só bloqueia as próximas liberações. [Lucas, 07/12] (FR-021)
- Q5: O staff também esbarra no `MaxUsuarios`? → A: sim, toda rota de liberação respeita o limite (o staff sobe a sobrescrita da licença); reativar acesso com o produto conta como liberação. [Lucas, 07/12] (FR-019)
- Q6: `MaxUnidades` com licenças em dois produtos? → A: vale o menor entre as licenças não canceladas; reativar unidade conta como criar. [Lucas, 07/12] (FR-020)
- Q7: Módulos? → A: catálogo fixo por migração; o staff só lista. [Lucas, 07/12] (FR-006)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Staff monta o catálogo de planos de um produto (Priority: P1)

O staff cria e mantém os planos de cada produto: código, nome, módulos incluídos, limites padrão e valores padrão de parâmetros. É a base de tudo o que vem depois.

**Why this priority**: sem catálogo não há licença com plano, nem limite, nem módulo por cliente.

**Independent Test**: criar o plano `BOT_INICIAL` do `TARSYSBOT` com `BOT.CORE` e `BOT.AUTOMACOES`, `MaxUsuarios = 2` e `MaxInstancias = 1`; listar e ler o plano com esses dados.

**Acceptance Scenarios**:

1. **Given** o staff logado, **When** cria um plano com código, nome, produto, módulos do mesmo produto e limites, **Then** recebe `201` com o plano criado.
2. **Given** um plano `BOT_INICIAL` no `TARSYSBOT`, **When** o staff cria outro com o mesmo código no mesmo produto, **Then** recebe `409 CONFLITO`.
3. **Given** um plano do `TARSYSBOT`, **When** o staff inclui um módulo `CRM.*`, um limite fora do catálogo ou um limite negativo, **Then** recebe `400 VALIDACAO` e nada muda.
4. **Given** um plano usado por licenças, **When** o staff altera os módulos ou os limites dele, **Then** a configuração de cada empresa com licença não cancelada desse plano muda e cada uma recebe `ConfiguracaoTenantAlterada` [Lucas, 07/12, Q3].
5. **Given** um plano arquivado, **When** o staff tenta dar esse plano a uma licença nova ou trocar uma licença para ele, **Then** recebe `422 REGRA_NEGOCIO`; as licenças que já o usam continuam como estão.

---

### User Story 2 - A licença usa um plano do catálogo e pode sobrescrever limites (Priority: P1)

Ao criar ou editar a licença, o staff escolhe um plano do catálogo do produto e, se o contrato do cliente pedir, sobrescreve limites (ex.: plano com 2 usuários, cliente comprou 5).

**Why this priority**: é o que liga a empresa ao plano; sem isso, os limites e módulos não chegam ao cliente.

**Independent Test**: dar à licença Bot do piloto o plano `BOT_INICIAL` com `MaxUsuarios = 5`; a configuração do Bot mostra os módulos do plano e `limites = { MaxUsuarios: 5, MaxInstancias: 1 }`.

**Acceptance Scenarios**:

1. **Given** um plano ativo do produto, **When** o staff cria ou edita a licença com esse plano, **Then** a licença passa a apontar para ele e a empresa recebe `ConfiguracaoTenantAlterada` se a configuração mudou.
2. **Given** um plano de outro produto ou inexistente, **When** o staff o usa numa licença, **Then** recebe `400 VALIDACAO` (campo `plano`).
3. **Given** uma licença com sobrescrita `MaxUsuarios = 5` num plano com `MaxUsuarios = 2`, **When** o produto lê a configuração, **Then** `limites.MaxUsuarios = 5` e os outros limites vêm do plano.
4. **Given** uma sobrescrita, **When** o staff a remove, **Then** o limite volta ao do plano.
5. **Given** as licenças que existiam antes desta feature (plano em texto livre), **When** a migração roda, **Then** cada uma aponta para um plano do catálogo que mantém o comportamento de hoje: todos os módulos do produto e nenhum limite [Lucas, 07/12, Q1].

---

### User Story 3 - Limites de usuários e de unidades aplicados (Priority: P1)

Com o limite definido, o Backoffice não deixa passar dele: liberar o produto para mais um acesso além de `MaxUsuarios`, ou criar mais uma unidade além de `MaxUnidades`, dá 422. A área "Minha empresa" mostra quantas vagas existem.

**Why this priority**: é a regra comercial que a Tarsys precisa no piloto para vender por faixa de usuários.

**Independent Test**: licença Bot com `MaxUsuarios = 2` e dois acessos com o Bot; o Administrador tenta liberar o Bot para um terceiro e recebe `422 LIMITE_LICENCA_ATINGIDO`; `GET /api/v1/empresa` mostra `vagasUsadas = 2`, `vagasTotal = 2`.

**Acceptance Scenarios**:

1. **Given** `MaxUsuarios = 2` e dois acessos `Pendente` ou `Ativo` com o produto, **When** o Administrador, o Gerente ou o staff cria um acesso com o produto, inclui o produto num acesso existente ou reativa um acesso que tem o produto, **Then** recebe `422 LIMITE_LICENCA_ATINGIDO` e nada é gravado [Lucas, 07/12, Q5].
2. **Given** a mesma situação, **When** um acesso com o produto é desativado, **Then** a vaga volta e a liberação seguinte passa.
3. **Given** `MaxUnidades = 3` e três unidades ativas, **When** o staff cria ou reativa uma unidade, **Then** recebe `422 LIMITE_LICENCA_ATINGIDO` [Lucas, 07/12, Q6].
4. **Given** a empresa com licença em dois produtos com `MaxUnidades` diferentes, **When** o staff cria unidade, **Then** vale o **menor** `MaxUnidades` entre as licenças não canceladas da empresa [Lucas, 07/12, Q6].
5. **Given** o staff baixa `MaxUsuarios` de 5 para 2 com 4 acessos usando o produto, **When** a mudança é gravada, **Then** nenhum acesso perde o produto; só novas liberações são recusadas até o uso ficar abaixo do limite [Lucas, 07/12, Q4].
6. **Given** um staff em sessão de suporte na empresa, **When** as vagas são contadas, **Then** o staff não conta (a sessão de suporte não cria acesso na empresa).
7. **Given** uma licença sem `MaxUsuarios` (nem no plano nem na sobrescrita), **When** o Administrador libera o produto, **Then** passa sem limite e `vagasTotal = null`.

---

### User Story 4 - Exceção de módulo por empresa (Priority: P2)

O staff liga um módulo que o plano não inclui (ex.: trial de `BOT.CAMPANHAS`) ou desliga um que o plano inclui, só para uma empresa.

**Why this priority**: resolve casos comerciais pontuais sem criar um plano por cliente; não é necessário para o primeiro uso dos limites.

**Independent Test**: com `BOT_INICIAL` (sem `BOT.CAMPANHAS`), ligar `BOT.CAMPANHAS` para o piloto; a configuração do Bot do piloto passa a ter `BOT.CAMPANHAS`, a de outra empresa com o mesmo plano não.

**Acceptance Scenarios**:

1. **Given** um módulo fora do plano, **When** o staff cria a exceção "ligado" para a empresa, **Then** o módulo aparece em `modulos` da configuração dessa empresa e ela recebe `ConfiguracaoTenantAlterada`.
2. **Given** um módulo do plano, **When** o staff cria a exceção "desligado", **Then** o módulo sai de `modulos` só dessa empresa.
3. **Given** uma exceção, **When** o staff a remove, **Then** vale de novo o plano.
4. **Given** o módulo `*.CORE` do produto, **When** o staff tenta desligá-lo, **Then** recebe `422 REGRA_NEGOCIO` (o núcleo sempre vai junto). [Proposta]
5. **Given** uma exceção já existente para a empresa e o módulo, **When** o staff cria outra, **Then** a exceção é substituída (uma por empresa e módulo).

---

### User Story 5 - Parâmetros dos produtos com cascata Empresa → Plano → Sistema (Priority: P2)

O staff cadastra as definições de parâmetro dos módulos dos produtos (chave, tipo, padrão, escopos permitidos, faixa) e dá valores no plano e na empresa. A configuração manda o valor resolvido.

**Why this priority**: os produtos já leem `parametros` na configuração, mas hoje a lista dos produtos é vazia; sem isso, cada regra variável vira código por cliente (anti-objetivo da visão §2).

**Independent Test**: criar `bot.envios.bloqueioPercentual` (int, padrão 100, faixa 50–200, escopos Sistema, Plano, Empresa); valor 120 no plano `BOT_INICIAL`; a configuração do piloto mostra 120; com valor 150 na empresa, mostra 150; sem os dois, 100.

**Acceptance Scenarios**:

1. **Given** o staff logado, **When** cria uma definição para um módulo `CRM.*` ou `BOT.*` com tipo, padrão válido e escopos, **Then** recebe `201` e a definição entra na configuração de toda empresa com licença do produto (cada uma recebe `ConfiguracaoTenantAlterada`).
2. **Given** uma definição que permite o escopo Plano, **When** o staff dá valor no plano, **Then** as empresas desse plano sem valor próprio passam a receber esse valor.
3. **Given** um valor fora do tipo ou da faixa, **When** o staff grava, **Then** recebe `400 VALIDACAO` ou `422 PARAMETRO_FORA_DA_FAIXA` e nada muda.
4. **Given** uma definição que não permite o escopo pedido, **When** o staff grava nesse escopo, **Then** recebe `422 REGRA_NEGOCIO`.
5. **Given** um valor na empresa, **When** o staff o remove, **Then** a empresa volta a receber o valor do plano (ou o padrão).
6. **Given** um parâmetro `auth.*`, **When** o staff tenta dar valor no escopo Plano, **Then** recebe `422 REGRA_NEGOCIO` (só Sistema e Empresa).
7. **Given** a chave, o tipo ou o módulo de uma definição existente, **When** o staff tenta mudá-los, **Then** recebe `400 VALIDACAO`: são o contrato com o produto. [Proposta]

---

### User Story 6 - O produto recebe módulos, limites e parâmetros resolvidos (Priority: P1)

O CRM e o Bot leem a configuração da 004 e recebem, já resolvidos, os módulos (plano + exceções), os limites (plano + sobrescrita) e os parâmetros (Empresa → Plano → Sistema), com `ConfiguracaoTenantAlterada` sempre que algo disso muda.

**Why this priority**: é a entrega para os produtos; o resto é como o staff chega lá.

**Independent Test**: o "Pronto quando" (FR-028).

**Acceptance Scenarios**:

1. **Given** a licença com plano, sobrescritas, exceções e valores de parâmetro, **When** o `bot-api` lê a configuração, **Then** recebe `modulos`, `limites` e `parametros` resolvidos, válidos no schema `configuracao.v1`, e `licenca.plano` com o código do plano.
2. **Given** qualquer mudança que altere o que uma empresa recebe (plano, licença, exceção, definição ou valor de parâmetro), **When** é gravada, **Then** cada empresa afetada recebe `ConfiguracaoTenantAlterada` para o produto afetado e o ETag muda; mudança que não altera a configuração de uma empresa não gera evento para ela. [Proposta]
3. **Given** um plano com mil empresas, **When** o staff altera o plano, **Then** os eventos de todas elas vão para a outbox na mesma transação da alteração (nenhuma fica sem aviso).

---

### Edge Cases

- **Plano sem módulos**: recusado (`400 VALIDACAO`): todo plano inclui ao menos o `*.CORE` do produto. [Proposta]
- **Arquivar plano em uso**: permitido; as licenças continuam nele; ele só sai da lista de escolha. Reativar o plano é permitido. Apagar plano não existe. [Proposta]
- **Exceção de um módulo de outro produto**: `400 VALIDACAO`.
- **Exceção numa empresa sem licença do produto**: recusada com `422 REGRA_NEGOCIO` (FR-011). [Proposta]
- **Licença cancelada**: não conta para `MaxUnidades`; a configuração continua respondendo com a licença cancelada (004, FR-005) e os módulos e limites do plano dela.
- **Liberação de vários produtos de uma vez** (criação do acesso com CRM e Bot): se um deles estoura o limite, nada é gravado e o 422 diz qual produto (`detail` e `errors.produtos`). [Proposta]
- **Corrida em duas liberações simultâneas da última vaga**: as duas não podem passar. [Builder: trava por empresa e produto ou verificação na mesma transação]
- **Alteração de faixa de uma definição** com valores gravados que ficam fora: recusada com `409 CONFLITO` listando os escopos fora. [Proposta]
- **Limite 0**: aceito (`MaxUsuarios = 0` = nenhum acesso novo com o produto). Chave ausente = sem limite.
- **Empresa `TARSYS`**: não recebe plano nem limite (o produto `BACKOFFICE` não é licenciável, spec 002); o staff não esbarra em `MaxUsuarios`.
- **Licença `Trial`**: limites iguais aos de qualquer licença (o plano manda).

## Requirements *(mandatory)*

### Functional Requirements

**Plano (catálogo)**

- **FR-001**: O staff MUST criar, listar, ler, editar, arquivar e reativar planos por produto licenciável (`CRM`, `TARSYSBOT`). Campos: `codigo` (único por produto, maiúsculas, dígitos e `_`, imutável), `nome`, `descricao` opcional, `modulos` (códigos do catálogo do mesmo produto, ao menos o `*.CORE`), `limites` (mapa do catálogo de limites → inteiro ≥ 0), valores padrão de parâmetro (gravados no escopo Plano pela API de parâmetros, FR-015, e mostrados na leitura do plano) e situação (`Ativo | Arquivado`). Não há exclusão. [Proposta, visão §8.1]
- **FR-002**: O catálogo de limites MUST ser fixo: `MaxUsuarios`, `MaxUnidades`, `MaxInstancias`, `MaxMensagensMes`. Outra chave → `400 VALIDACAO`. Novo limite = mudança de código e de contrato. [Lucas, 07/12, Q2]
- **FR-003**: Alterar módulos, limites ou valores de parâmetro de um plano MUST valer na hora para todas as licenças não canceladas que o usam, com `ConfiguracaoTenantAlterada` para cada empresa afetada (FR-025). Não há versão de plano. [Lucas, 07/12, Q3]
- **FR-004**: Plano `Arquivado` MUST NOT ser escolhido para licença nova nem para troca de plano (`422 REGRA_NEGOCIO`); as licenças que já o usam não mudam.
- **FR-005**: Preço, moeda, faixas comerciais e itens extras MUST NOT entrar no plano nesta feature (008).

**Módulos**

- **FR-006**: O catálogo de módulos MUST continuar fixo por migração (os 10 da 004: `CRM.CORE`, `CRM.VENDA_RAPIDA`, `CRM.IMPORTACAO`, `CRM.FUNIL`, `CRM.INTERACOES`, `BOT.CORE`, `BOT.ATENDIMENTO`, `BOT.AUTOMACOES`, `BOT.CAMPANHAS`, `BOT.FLUXOS`); o staff só lista (`GET`, por produto). Módulo novo = migração, porque precisa de código no produto. [Lucas, 07/12, Q7]

**Licença com plano**

- **FR-007**: Criar e editar licença MUST exigir `plano` = código de um plano do catálogo do mesmo produto (`400 VALIDACAO` se não existir ou for de outro produto; `422` se arquivado, FR-004). O texto livre da 002 deixa de ser aceito.
- **FR-008**: A licença MUST aceitar `limites` de sobrescrita (mesmo catálogo do FR-002, inteiro ≥ 0); chave ausente na sobrescrita = vale o plano. O limite efetivo de cada chave é a sobrescrita, se houver, senão o do plano, senão sem limite.
- **FR-009**: A migração MUST ligar cada licença existente a um plano do catálogo sem mudar os módulos, limites e parâmetros que o produto recebe (só `licenca.plano` passa do texto ao código): um plano por produto e texto distinto de plano, com o código derivado do texto, todos os módulos do produto e nenhum limite. [Lucas, 07/12, Q1]
- **FR-010**: A resposta da licença (staff) MUST trazer o plano (código e nome), a sobrescrita e os limites efetivos.

**Exceção de módulo (ModuloEmpresa)**

- **FR-011**: O staff MUST criar (ligar ou desligar), listar e remover exceções de módulo por empresa; uma por empresa e módulo (criar de novo substitui). Só para empresa com licença não cancelada do produto do módulo (`422 REGRA_NEGOCIO`). Sem data de fim nesta feature. [Proposta]
- **FR-012**: Os módulos efetivos de uma empresa num produto MUST ser: módulos do plano da licença, mais as exceções "ligado", menos as exceções "desligado". O `*.CORE` MUST NOT ser desligado (`422 REGRA_NEGOCIO`).

**Parâmetros dos produtos**

- **FR-013**: O staff MUST criar, listar, ler e editar definições de parâmetro de módulos `CRM.*` e `BOT.*`: `chave` (prefixo `crm.` ou `bot.`, formato do schema), `tipo`, `valorPadrao` (nível Sistema), `modulo`, `escoposPermitidos` (subconjunto de `Sistema`, `Plano`, `Empresa`, `Unidade`, com `Sistema` sempre), `descricao`, faixa (mín/máx) e valores do enum. Chave, tipo e módulo são imutáveis. Não há exclusão. [Proposta, visão §8.1, §8.3]
- **FR-014**: As definições `auth.*` (módulo `BACKOFFICE.AUTH`) MUST continuar fora dessa API de criação e edição (seed); o staff só lista e dá valor no escopo Empresa, como já previsto. [Lucas, 26/11]
- **FR-015**: O staff MUST gravar e remover valores de parâmetro nos escopos Plano (`planoId`) e Empresa (`empresaId`), conferindo escopo permitido (`422 REGRA_NEGOCIO`), tipo (`400 VALIDACAO`) e faixa (`422 PARAMETRO_FORA_DA_FAIXA`). O escopo Unidade não é gravado no Backoffice (fica no CRM). [Proposta, visão §8.2]
- **FR-016**: A resolução MUST ser Empresa → Plano (o plano da licença do produto) → Sistema (`valorPadrao`); o primeiro valor encontrado vence.
- **FR-017**: Editar a faixa ou os valores do enum de uma definição MUST ser recusado (`409 CONFLITO`) se algum valor gravado (padrão, plano ou empresa) ficar fora; o `detail` diz quais escopos.
- **FR-018**: Os nomes dos escopos no contrato com os produtos MUST seguir a 004 (`Empresa` → `Tenant`).

**Limites aplicados no Backoffice**

- **FR-019**: Ao liberar um produto para um acesso — criar acesso com o produto, incluir o produto num acesso, reativar acesso que tem o produto —, por qualquer rota (Minha empresa ou staff), o Backoffice MUST recusar com `422 LIMITE_LICENCA_ATINGIDO` se os acessos `Pendente` ou `Ativo` da empresa com o produto já forem ≥ `MaxUsuarios` efetivo. Nada é gravado; o `detail` diz o produto e o limite. [Lucas, 07/12, Q5]
- **FR-020**: Ao criar ou reativar unidade, o Backoffice MUST recusar com `422 LIMITE_LICENCA_ATINGIDO` se as unidades ativas da empresa já forem ≥ o menor `MaxUnidades` efetivo entre as licenças não canceladas dela. [Lucas, 07/12, Q6]
- **FR-021**: Baixar um limite abaixo do uso atual MUST ser aceito e não mexer em nada existente; só as liberações e criações seguintes são recusadas até o uso ficar abaixo. [Lucas, 07/12, Q4]
- **FR-022**: Duas liberações simultâneas da última vaga MUST NOT passar as duas (teste de concorrência).
- **FR-023**: `vagasTotal` em `GET /api/v1/empresa` MUST trazer o `MaxUsuarios` efetivo do produto, ou `null` sem limite. A contagem `vagasUsadas` não muda (005).
- **FR-024**: A sessão de suporte do staff MUST continuar fora da contagem (não cria acesso na empresa); teste que conta as vagas com uma sessão de suporte aberta.

**Configuração e eventos**

- **FR-025**: A configuração (`configuracao.v1`) MUST trazer `licenca.plano` = código do plano, `modulos` efetivos (FR-012), `limites` efetivos (FR-008) e `parametros` resolvidos (FR-016), sem mudar o schema (só a descrição de `limites`, que deixa de dizer "vazio até o catálogo de planos").
- **FR-026**: Toda gravação que muda a configuração de uma empresa num produto (plano, licença, sobrescrita, exceção, definição, valor de parâmetro) MUST gravar `ConfiguracaoTenantAlterada` v1 para cada empresa e produto afetados, na mesma transação (outbox da 001/004). Mudança sem efeito na configuração de uma empresa não gera evento para ela; a edição e a mudança de status da licença continuam avisando sempre, como na 004 (research R10).
- **FR-027**: Toda alteração desta feature MUST ser auditada pelo interceptor da 001 (plano, exceção, definição, valor, licença).

**Pronto quando**

- **FR-028**: Teste automatizado de ponta a ponta: o staff cria o plano `BOT_INICIAL` (`BOT.CORE`, `BOT.AUTOMACOES`; `MaxUsuarios = 2`, `MaxInstancias = 1`), põe a licença Bot do piloto nesse plano, liga a exceção `BOT.CAMPANHAS` e cria `bot.envios.bloqueioPercentual` com valor 120 no plano; o receptor de teste recebe `ConfiguracaoTenantAlterada` e o `bot-api` lê a configuração com os módulos `BOT.AUTOMACOES`, `BOT.CAMPANHAS`, `BOT.CORE`, `limites = { MaxInstancias: 1, MaxUsuarios: 2 }` e o parâmetro em 120; com dois acessos com o Bot, o Administrador recebe `422 LIMITE_LICENCA_ATINGIDO` ao liberar o Bot para um terceiro e `GET /api/v1/empresa` mostra `vagasTotal = 2`.

**Contrato e documentação**

- **FR-029**: Os endpoints novos MUST estar no OpenAPI com testes de contrato (padrão da 004–006) e os fluxos do front escritos (seção "Fluxos para o front").

### Key Entities

- **Plano**: produto, código, nome, descrição, situação (`Ativo | Arquivado`), módulos incluídos (`PlanoModulo`), limites padrão. Valores padrão de parâmetro ficam em `ParametroValor` com escopo Plano.
- **Licenca** (alterada): passa a apontar para o plano do catálogo e ganha a sobrescrita de limites.
- **ModuloEmpresa**: empresa, módulo, ligado ou desligado.
- **ParametroDefinicao** (existente, 001): ganha definições de produto criadas pelo staff.
- **ParametroValor** (existente, 001): passa a aceitar o escopo Plano.
- **Modulo** (existente, 004): catálogo fixo, só leitura.

## Backoffice Tarsys — Impacto na plataforma *(mandatory)*

- **Feature do roadmap**: [007 — Planos, módulos e parâmetros](../../docs/produto/roadmap-features.md)
- **Módulo(s) afetado(s)**: Gestao (plano, licença, exceção, parâmetros, configuração, limite de unidades). Identidade (limite de usuários na liberação de produto e `vagasTotal`), lendo a Gestao pela `IGestaoConsulta`. Comum: `ConfiguracaoTenantAlterada` pela outbox.
- **Quem usa**: staff da Tarsys (catálogo, licenças, exceções, parâmetros); Administrador e Gerente (passam a esbarrar no limite e ver as vagas).
- **Parâmetros novos**: nenhum do Backoffice. Os parâmetros dos produtos passam a ser cadastrados pelo staff.
- **Contratos com os produtos** (`docs/contratos/`): `configuracao.v1` sem mudança de formato; `modulos`, `limites` e `parametros` passam a ter conteúdo real (antes: todos os módulos, `{}` e lista só com o que existisse). `licenca.plano` passa a ser um código do catálogo. Avisar CRM e Bot: **sim** — (1) tratar `modulos` como lista real (módulo fora = funcionalidade desligada); (2) aplicar `MaxInstancias` e `MaxMensagensMes` quando vierem; (3) ler os parâmetros `crm.*`/`bot.*` da configuração e combinar com o staff as chaves, tipos e padrões de cada produto.
- **Impacto em outras empresas**: alterar um plano muda a configuração de todas as empresas dele (de propósito, FR-003); exceções e valores de empresa só afetam a empresa. Testes de isolamento: exceção e valor de uma empresa não aparecem em outra do mesmo plano.
- **Serve para todos os clientes e produtos?** Sim: planos e parâmetros são catálogo, nunca regra por cliente no código (Art. I, visão §2 anti-objetivos).
- **Segurança e LGPD**: só o staff mexe no catálogo, nas exceções e nos parâmetros (chave provisória vale como no resto da API do staff); o Administrador do cliente só vê as vagas. Nenhum dado pessoal novo.

## Fluxos para o front *(mandatory)*

Painel do staff e área "Minha empresa" (fronts em outros projetos). Os arquivos serão escritos na implementação; esta tabela diz o que muda:

| Fluxo | Arquivo em `docs/front/` | Novo ou alterado | O que muda para o front |
|---|---|---|---|
| Planos e módulos | `16-staff-planos-e-modulos.md` | novo | Lista de planos por produto (filtro de situação), criar e editar (módulos do produto em checkboxes com o `*.CORE` travado, limites do catálogo com "sem limite"), arquivar e reativar; lista de módulos por produto; aviso "alterar o plano muda a configuração de N empresas" |
| Exceções de módulo | `16-staff-planos-e-modulos.md` | novo | Na empresa: módulos efetivos por produto, com origem (plano, ligado por exceção, desligado por exceção); ligar, desligar, remover exceção |
| Parâmetros | `17-staff-parametros.md` | novo | Definições por produto e módulo (criar, editar descrição, padrão e faixa; chave, tipo e módulo travados), valor no plano e na empresa com o valor resolvido e a origem; tratar `PARAMETRO_FORA_DA_FAIXA` e o 409 de faixa |
| Licenças | `12-staff-licencas.md` | alterado | Plano vira seleção do catálogo (só ativos do produto); sobrescrita de limites; mostrar limites efetivos e vagas usadas |
| Unidades | `11-staff-unidades.md` | alterado | Criar e reativar unidade podem dar `422 LIMITE_LICENCA_ATINGIDO` (`MaxUnidades`) |
| Acessos do staff | `13-staff-acessos.md` | alterado | Liberar produto pode dar `422 LIMITE_LICENCA_ATINGIDO` (`MaxUsuarios`) |
| Minha empresa | `09-minha-empresa-gestao-de-acessos.md` | alterado | `vagasTotal` preenchido; 422 ao criar, alterar ou reativar acesso; desabilitar o produto quando `vagasUsadas ≥ vagasTotal` |
| Empresas | `10-staff-empresas.md` | alterado | Atalhos para exceções de módulo e valores de parâmetro da empresa |
| Referência comum | `00-referencia-comum.md` | alterado | `LIMITE_LICENCA_ATINGIDO` passa de "previsto" a em uso, com o formato do `detail` |
| Índice | `README.md` | alterado | Inclui 16 e 17 |

- **Detalhes ainda abertos para o front**: a ordem e o agrupamento dos parâmetros na tela (por módulo é a proposta); o texto do aviso de impacto ao alterar plano.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: O "Pronto quando" passa num teste automatizado de ponta a ponta (FR-028).
- **SC-002**: Nenhum caminho de liberação de produto ou de criação de unidade passa do limite: 100% das rotas que liberam produto (criar, alterar, reativar acesso; Minha empresa e staff) e que criam ou reativam unidade têm teste do 422, inclusive o de concorrência (FR-022).
- **SC-003**: Toda mudança que altera a configuração de uma empresa gera exatamente um `ConfiguracaoTenantAlterada` por empresa e produto afetados, e nenhuma empresa não afetada recebe evento (testes por tipo de mudança).
- **SC-004**: A migração não muda os módulos, os limites nem os parâmetros que um produto recebe: toda licença existente fica num plano com todos os módulos do produto e sem limites (teste da migração com licenças em texto livre); só `licenca.plano` passa do texto ao código.
- **SC-005**: O login, a gestão de acessos e o modo suporte não regridem: a suíte da 001–006 continua verde.
- **SC-006**: Os fluxos 16 e 17 e as alterações de 09–13 permitem ao painel e à área "Minha empresa" implementar a feature sem consultar o código.

## Assumptions

- Base da 001 a 006 na `main` (b5dcdd9): configuração com ETag e `ConfiguracaoTenantAlterada` (004), contagem de vagas e `vagasTotal = null` (005), sessão de suporte sem acesso na empresa (006), catálogo fixo de módulos (004) e catálogo de parâmetros com Sistema e Empresa (001).
- O código do plano aparece em `licenca.plano` da configuração; os produtos não dependem do texto livre de hoje (só exibem).
- `MaxInstancias` e `MaxMensagensMes` são medidos e aplicados pelo produto (visão §8.4); o Backoffice só os guarda e envia.
- O nível Unidade dos parâmetros fica no CRM (visão §8.2); trazê-lo ao Backoffice é evolução prevista, sem número.
- O painel do staff ainda usa a chave provisória `X-Chave-Staff` fora de produção; as rotas novas seguem a mesma política da API do staff (como 002–006).
- Nenhum pacote novo previsto; se o plano precisar de um, vai para aprovação do Lucas (Art. IX).

## Perguntas abertas

Nenhuma. As Q1–Q7 foram respondidas no G1 (ver Clarifications).

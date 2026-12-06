# Feature Specification: Gestão de acessos ("Minha empresa")

**Feature Branch**: `005-gestao-de-acessos-minha-empresa`

**Created**: 2026-12-06

**Status**: Draft (aguardando o G1)

**Input**: User description: "Feature 005 do roadmap (docs/produto/roadmap-features.md): gestão de acessos 'Minha empresa'. API de acessos para Administrador e Gerente (visão §7.8), com as regras de cargo (§7.2), limite MaxUsuarios ao liberar produto (§8.4) só quando o plano definir o limite (até a 007 não há limite), filtro por empresa e testes de isolamento (Art. II), inclusive do Gerente fora das unidades dele. Pronto quando: o Administrador do piloto cria um Gerente; o Gerente cria um Colaborador sem e-mail com senha provisória e o desativa; o Gerente recebe CARGO_NAO_PERMITIDO ao tentar criar outro Gerente."

Legenda: **[Lucas]** = decidido pelo Lucas. **[Proposta]** = decisão do Claude, aceita até ser contestada. **[Builder]** = a critério de quem implementa.

## Contexto

Na 003 só o staff da Tarsys cria e mantém os acessos das empresas (`/api/v1/empresas/{empresaId}/acessos`). Esta feature dá ao próprio cliente essa gestão: o **Administrador** e o **Gerente** de uma empresa passam a cuidar das pessoas que entram nos produtos, pela área **"Minha empresa"** do front de login (cliente OIDC `conta-web`, escopo `backoffice.acessos`, já emitido pela 003) [Lucas, 26/11].

1. **API do cliente** (`/api/v1/acessos*` e `/api/v1/empresa`): a empresa vem sempre do token, nunca da URL nem do corpo.
2. **Regras de cargo** (visão §7.2): o Administrador cuida de todos; o Gerente só de colaboradores das unidades dele.
3. **Mesmos casos de uso do staff**: criar, alterar, desativar, reativar, senha provisória e reenviar convite são os da 003, com as restrições de quem pede. A revogação de sessões e o `AcessoRevogado` da 004 valem igual.
4. **Chave provisória do staff**: a 003 decidiu que a 005 remove o `X-Chave-Staff` [Lucas] (ver Q1).

Quem usa: Administrador e Gerente das empresas clientes (pela área "Minha empresa"); indiretamente, os colaboradores, que passam a ser criados pela própria empresa.

## Clarifications

### Session 2026-12-06

Decisões já tomadas em documentos aprovados e só aplicadas aqui:

- A tela é a área "Minha empresa" do front de `login.tarsys.com.br`, igual para todos os produtos; cliente OIDC `conta-web`, `aud = BACKOFFICE`, escopo `backoffice.acessos`; o authorize libera Administrador e Gerente de qualquer empresa e recusa Colaborador. [Lucas, 26/11 — visão §7.8]
- Cargos fixos, um por acesso, com lista de unidades que vale em todos os produtos; Gerente cria e desativa colaboradores das unidades dele e não cria gerente. [Lucas, 26/11 — visão §7.2]
- A 005 é a versão do cliente dos casos de uso de acessos do staff, com as regras de gerente. [Lucas — spec 003, FR-031a]
- O `X-Chave-Staff` vale fora de produção até a 005, e a 005 o remove. [Lucas — spec 003, FR-029] (reaberto na Q1)
- `MaxUsuarios` só é aplicado quando o plano definir o limite; até a 007 não há limite. [Proposta aceita, roadmap]

Perguntas abertas para o Lucas (recomendação em cada uma; ver "Perguntas abertas" no fim):

- Q1: Remover a chave do staff agora? → **pendente**
- Q2: O Gerente vê o e-mail dos colaboradores? → **pendente**
- Q3: O Gerente libera produtos para os colaboradores dele? → **pendente**
- Q4: Administrador e Gerente podem mexer no próprio acesso? → **pendente**

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Administrador cria e mantém os acessos da empresa (Priority: P1)

O Administrador entra na "Minha empresa" (fluxo 01 com `conta-web` e código por e-mail), vê todos os acessos da empresa e cria um Gerente com e-mail e as unidades dele. O Gerente recebe o convite (fluxo 04). O Administrador também altera cargo, unidades e produtos, desativa, reativa, gera senha provisória e reenvia convite, como o staff faz hoje.

**Why this priority**: é o que tira a Tarsys do caminho do dia a dia do cliente e a primeira parte do "Pronto quando".

**Independent Test**: com uma empresa, duas unidades, licença do CRM e um Administrador ativo, pedir o token do `conta-web`, listar, criar um Gerente com e-mail e conferir o convite na fila; alterar e desativar um acesso e conferir a revogação e o `AcessoRevogado`.

**Acceptance Scenarios**:

1. **Given** um Administrador logado no `conta-web`, **When** ele chama `GET /api/v1/acessos`, **Then** recebe só os acessos da empresa dele (todos os cargos), paginados.
2. **Given** o mesmo Administrador, **When** ele cria um Gerente com e-mail, uma unidade da empresa e o produto CRM, **Then** recebe 201 com `situacao = Pendente` e o convite entra na fila de e-mail.
3. **Given** um acesso ativo, **When** o Administrador altera cargo, unidades ou produtos com a `versao` atual, **Then** recebe 204, as sessões da pessoa caem e cada produto que ela tinha recebe `AcessoRevogado` `Alterado`.
4. **Given** o último Administrador ativo da empresa, **When** alguém tenta rebaixá-lo ou desativá-lo, **Then** recebe 403 `CARGO_NAO_PERMITIDO`.
5. **Given** um `id` de acesso de outra empresa, **When** o Administrador chama qualquer rota com esse `id`, **Then** recebe 404 `NAO_ENCONTRADO`.

---

### User Story 2 - Gerente cria e cuida dos colaboradores das unidades dele (Priority: P1)

O Gerente entra na "Minha empresa" e vê só os colaboradores que têm pelo menos uma unidade dele. Cria um Colaborador sem e-mail numa unidade dele, gera a senha provisória (fluxo 05) e passa para a pessoa. Depois desativa esse colaborador.

**Why this priority**: é o restante do "Pronto quando" e o caso do dia a dia de uma loja.

**Independent Test**: com o Gerente da unidade A, criar um Colaborador sem e-mail na unidade A, gerar a senha provisória, entrar com ela (troca obrigatória da 003) e desativar o colaborador.

**Acceptance Scenarios**:

1. **Given** um Gerente da unidade A, **When** ele cria um Colaborador sem e-mail só na unidade A, **Then** recebe 201 `Pendente`; **When** gera a senha provisória, **Then** recebe 200 com a senha e a validade, e a pessoa entra com ela e troca a senha.
2. **Given** esse colaborador, **When** o Gerente o desativa, **Then** recebe 204, as sessões caem e os produtos recebem `AcessoRevogado` `Desativado`.
3. **Given** o Gerente, **When** ele tenta criar um Gerente ou um Administrador, **Then** recebe 403 `CARGO_NAO_PERMITIDO`.
4. **Given** o Gerente da unidade A, **When** ele tenta criar ou alterar um colaborador dando a unidade B (que não é dele), **Then** recebe 403 `CARGO_NAO_PERMITIDO`.
5. **Given** um colaborador com as unidades A e B, **When** o Gerente da unidade A altera as unidades, **Then** ele só tira ou põe a unidade A; a B fica como estava.

---

### User Story 3 - Isolamento: ninguém vê nem mexe fora do que é seu (Priority: P1)

Toda rota do cliente filtra pela empresa do token. O Gerente não enxerga gerentes, administradores, nem colaboradores só de outras unidades. Um Colaborador não usa a área.

**Why this priority**: Art. II (isolamento entre empresas) e a regra do gerente; um erro aqui expõe dados de outra empresa ou de outra loja.

**Independent Test**: duas empresas com acessos e, na primeira, dois gerentes de unidades diferentes; cada chamada de um ator sobre um acesso que ele não pode ver devolve 404, e as listas só trazem o que ele pode ver.

**Acceptance Scenarios**:

1. **Given** dois Administradores de empresas diferentes, **When** um chama qualquer rota com o `id` de um acesso da outra empresa, **Then** recebe 404 e nada é alterado.
2. **Given** o Gerente da unidade A, **When** ele lista, lê, altera, desativa, reativa, gera senha ou reenvia convite de um colaborador só da unidade B, de um Gerente ou de um Administrador, **Then** recebe 404 `NAO_ENCONTRADO` (não revela que o acesso existe).
3. **Given** um Colaborador, **When** ele tenta o authorize do `conta-web`, **Then** recebe `access_denied` (003); com qualquer outro token (de produto, do staff, de serviço) as rotas `/api/v1/acessos*` respondem 403 `PROIBIDO`; sem token, 401.
4. **Given** um token do `conta-web`, **When** ele chama as rotas do staff (`/api/v1/empresas/...`), **Then** recebe 403.

---

### User Story 4 - Dados da empresa para os seletores (Priority: P2)

A tela pede `GET /api/v1/empresa` para montar os seletores de unidades e produtos do formulário.

**Why this priority**: sem isso a tela não sabe quais unidades e produtos oferecer; P2 porque o front ainda não existe.

**Independent Test**: com Administrador e Gerente da mesma empresa, conferir que o Administrador recebe todas as unidades ativas e o Gerente só as dele, e os dois recebem os produtos com licença não cancelada.

**Acceptance Scenarios**:

1. **Given** um Administrador, **When** ele chama `GET /api/v1/empresa`, **Then** recebe código, nome, todas as unidades (com `ativa`) e os produtos com licença não cancelada, com `vagasUsadas` e `vagasTotal = null`.
2. **Given** um Gerente, **When** ele chama a mesma rota, **Then** recebe só as unidades dele.

---

### User Story 5 - Staff sem a chave provisória (Priority: P3, depende da Q1)

O staff deixa de usar o `X-Chave-Staff` e passa a usar só o token do `backoffice-web`.

**Why this priority**: decidido na 003, mas hoje o staff só opera a homologação pela chave, porque o front do painel ainda não tem login (ver Q1).

**Independent Test**: com a chave configurada, uma chamada às rotas do staff só com `X-Chave-Staff` → 401 em qualquer ambiente; com o token do staff → 200.

**Acceptance Scenarios**:

1. **Given** qualquer ambiente, **When** alguém chama uma rota do staff só com `X-Chave-Staff`, **Then** recebe 401.
2. **Given** o token do staff, **When** ele chama a mesma rota, **Then** recebe 200, como hoje.

---

### Edge Cases

- **Gerente tirando a última unidade dele de um colaborador** que tem outras unidades: permitido; o colaborador some da lista desse Gerente. Se o colaborador ficaria sem nenhuma unidade: 400 `VALIDACAO` (regra que já existe). [Proposta]
- **Colaborador com unidade desativada**: a unidade continua na lista dele; o Gerente dessa unidade continua vendo o colaborador. Criar ou dar unidade desativada: recusado (regra da 003).
- **Gerente que também perde a unidade** (o Administrador tira a unidade A do Gerente): as sessões dele caem (regra da 003) e, no token novo, ele já não vê os colaboradores só da unidade A.
- **Reenviar convite de acesso sem e-mail ou já ativo**: 422 `REGRA_NEGOCIO` (regra da 003).
- **Reativar acesso já ativo** ou desativar já desativado: como no staff (409 `CONFLITO` / 422), mesmas mensagens. [Builder: seguir a 003]
- **`versao` desatualizada** no `PUT`: 409 `CONFLITO`.
- **Empresa desativada**: o Administrador e o Gerente não conseguem token (004); nenhuma rota do cliente é alcançável.
- **Licença de um produto cancelada**: o produto some dos seletores e não pode ser dado; quem já tinha continua com ele na lista (o authorize já recusa o token).
- **Usuário igual a um de outra empresa**: permitido; o usuário é único só na empresa.
- **Administrador sem lista de produtos** na criação de outro Administrador: recebe todos os licenciados (regra da 003).
- **Token do `conta-web` emitido antes de uma mudança de cargo** do próprio Administrador/Gerente: as sessões caíram na mudança; a renovação falha e a tela volta ao login (fluxo 07).

## Requirements *(mandatory)*

### Functional Requirements

**Acesso à área**

- **FR-001**: As rotas `/api/v1/empresa` e `/api/v1/acessos*` MUST aceitar só o token de pessoa do cliente `conta-web` com o escopo `backoffice.acessos` e cargo `Administrador` ou `Gerente`; outro token → 403 `PROIBIDO`; sem token → 401. (visão §7.8)
- **FR-002**: A empresa de toda operação MUST vir da claim `tenant_id` do token; nenhuma rota do cliente recebe a empresa na URL ou no corpo. Acesso de outra empresa → 404 `NAO_ENCONTRADO`. (Art. II)
- **FR-003**: Os cargos e as unidades de quem pede MUST ser lidos do acesso no banco (não só das claims), para que uma mudança recente valha mesmo antes de o token vencer. [Proposta]

**Regras por cargo** (visão §7.2)

- **FR-004**: O Administrador MUST ver e manter todos os acessos da empresa, de qualquer cargo (exceto `StaffTarsys`), com as regras da 003: e-mail obrigatório para Administrador e Gerente; unidades ativas da empresa; produtos só com licença não cancelada (nunca `BACKOFFICE`); não rebaixar nem desativar o último Administrador ativo (403 `CARGO_NAO_PERMITIDO`).
- **FR-005**: O Gerente MUST ver só os acessos de cargo `Colaborador` que têm pelo menos uma unidade dele; qualquer outro acesso, para ele, não existe (404 `NAO_ENCONTRADO`, inclusive em lista, leitura e ações).
- **FR-006**: O Gerente MUST criar só `Colaborador`, e só com unidades dele; outro cargo ou unidade que não é dele → 403 `CARGO_NAO_PERMITIDO`.
- **FR-007**: Ao alterar um colaborador, o Gerente MUST mexer só nas unidades dele: as unidades que não são dele ficam como estavam, e mudar o cargo → 403 `CARGO_NAO_PERMITIDO`.
- **FR-008**: O Gerente MUST poder desativar, reativar, gerar senha provisória e reenviar convite dos colaboradores que ele vê (FR-005).
- **FR-009**: Liberar produtos: [Q3, recomendação: o Gerente pode liberar e tirar produtos dos colaboradores que vê, dentro dos licenciados].
- **FR-010**: Ações sobre o próprio acesso: [Q4, recomendação: recusadas na área com 403 `CARGO_NAO_PERMITIDO`; senha pelo fluxo de troca da 003].

**Casos de uso e efeitos**

- **FR-011**: As operações do cliente MUST usar os mesmos casos de uso do staff (criar, alterar, desativar, reativar, senha provisória, reenviar convite), com as mesmas validações, mensagens, revogação de sessões e eventos `AcessoRevogado` (004). Só muda quem pode o quê.
- **FR-012**: Toda operação do cliente MUST entrar na auditoria com quem fez (acesso e cargo do token), a empresa e o acesso alvo, como as do staff.
- **FR-013**: `GET /api/v1/acessos` MUST aceitar filtros por situação, unidade e busca (nome ou usuário), paginação (`pagina` ≥ 1, `tamanhoPagina` 1–100, padrão 50) e devolver `total`; cada item traz `id`, `nome`, `usuario`, `email` (ver Q2), `cargo`, `unidades`, `produtos`, `situacao` e `versao`.
- **FR-014**: `GET /api/v1/acessos/{id}` MUST devolver os campos da lista mais `doisFatores`, `bloqueado` e `senhaProvisoriaAte`, como no staff.
- **FR-015**: `PUT /api/v1/acessos/{id}` MUST exigir a `versao`; diferente da atual → 409 `CONFLITO`.

**Empresa e limites**

- **FR-016**: `GET /api/v1/empresa` MUST devolver `codigo`, `nome`, `unidades` (`id`, `nome`, `ativa`; todas para o Administrador, só as dele para o Gerente) e `produtos` com licença não cancelada (`produto`, `vagasUsadas`, `vagasTotal`).
- **FR-017**: Enquanto não houver catálogo de planos (007), `vagasTotal` MUST ser `null` e nenhum limite de usuários é aplicado; a verificação de `MaxUsuarios` (422 `LIMITE_LICENCA_ATINGIDO`) entra com a 007 e o código fica documentado no fluxo 09. [Proposta, sobre a decisão de 01/12]

**Chave provisória do staff**

- **FR-018**: [Q1, recomendação: manter o `X-Chave-Staff` em Development, Testes e Staging até o painel do staff ter login, e removê-lo numa mudança própria quando o front do painel entrar; em Production ele já não vale].

**Contrato e testes**

- **FR-019**: Um contrato OpenAPI da API do cliente MUST ficar em `specs/005-.../contracts/` e um teste MUST conferir rotas e métodos contra o OpenAPI gerado (como na 004).
- **FR-020**: Testes de isolamento MUST cobrir, para cada rota do cliente: Administrador de outra empresa; Gerente sobre colaborador só de outra unidade, sobre Gerente e sobre Administrador; Colaborador e tokens de outros clientes. (Art. II)
- **FR-021**: Um teste de ponta a ponta MUST provar o "Pronto quando": o Administrador do piloto cria um Gerente; o Gerente cria um Colaborador sem e-mail, gera a senha provisória e o desativa; o Gerente recebe `CARGO_NAO_PERMITIDO` ao tentar criar outro Gerente.

### Key Entities

- **Acesso** (`identidade`, já existe): nenhum campo novo previsto. Ganha a noção de "quem pede" (ator: staff, Administrador ou Gerente) nas regras dos casos de uso.
- **Ator** (não é tabela): o acesso de quem pede, lido do banco a partir do token (FR-003), com cargo e unidades.
- **Empresa, Unidade, Licença** (`gestao`, já existem): só leitura, pela consulta entre módulos da 003.

## Backoffice Tarsys — Impacto na plataforma *(mandatory)*

- **Feature do roadmap**: [005 — Gestão de acessos ("Minha empresa")](../../docs/produto/roadmap-features.md)
- **Módulo(s) afetado(s)**: Identidade (rotas do cliente, regras por ator nos casos de uso de acessos; chave do staff, conforme a Q1). Gestao só é lida (empresa, unidades, licenças), pela consulta da 003, sem FK entre schemas.
- **Quem usa**: Administrador e Gerente das empresas clientes (área "Minha empresa"); o staff continua com as rotas dele.
- **Parâmetros novos**: nenhum.
- **Contratos com os produtos** (`docs/contratos/`): nenhuma mudança. `AcessoRevogado` sai igual, agora também por ações do cliente. Avisar CRM e Bot: **não** precisa (o link para a "Minha empresa" já está no aviso da 003).
- **Impacto em outras empresas**: nenhum; toda operação é da empresa do token (FR-002), com teste (FR-020).
- **Serve para todos os clientes e produtos?** Sim (Art. I).
- **Segurança e LGPD**: o Gerente só vê colaboradores das unidades dele; acessos fora do alcance respondem 404; toda ação é auditada com o ator; e-mail para o Gerente conforme a Q2; a senha provisória só aparece na resposta da geração (como na 003).

## Fluxos para o front *(mandatory)*

Área "Minha empresa" (novo front, ainda não existe) e painel do staff. Os arquivos serão atualizados na implementação; esta tabela diz o que muda:

| Fluxo | Arquivo em `docs/front/` | Novo ou alterado | O que muda para o front |
|---|---|---|---|
| Minha empresa | `09-minha-empresa-gestao-de-acessos.md` | alterado | Sai de **[Proposta]** para definido: rotas, paginação, `versao`, `GET /empresa` com `vagasTotal = null`, regras do Gerente (404 fora do alcance, 403 por cargo ou unidade), respostas das Q2–Q4 |
| Primeiro acesso por convite | `04-primeiro-acesso-por-convite.md` | alterado | Reenviar convite pela "Minha empresa": Administrador para todos, Gerente para os colaboradores dele (e não "quem criou") |
| Senha provisória | `05-senha-provisoria-e-troca-obrigatoria.md` | alterado | `POST /api/v1/acessos/{id}/senha-provisoria` deixa de ser só planejado |
| Referência comum | `00-referencia-comum.md` | alterado | Chave do staff conforme a Q1 |
| Staff: empresas, acessos, falhas | `10`, `13`, `14` | alterado | Texto "até a 005" da chave conforme a Q1; `13` aponta para o `09` como versão do cliente |
| Índice | `README.md` | alterado | `09` passa a "Definido" |

- **Detalhes ainda abertos para o front**: os das Q2–Q4.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: O "Pronto quando" passa num teste automatizado de ponta a ponta (FR-021).
- **SC-002**: 100% das rotas do cliente têm teste de isolamento por empresa e pela regra do Gerente (FR-020); nenhum teste devolve dado de outra empresa ou de unidade fora do alcance.
- **SC-003**: Um Administrador ou Gerente cria um acesso e, com e-mail, o convite sai sem passar pela Tarsys; sem e-mail, a pessoa entra com a senha provisória no mesmo dia.
- **SC-004**: As rotas do staff continuam com o mesmo comportamento (testes da 003 e da 004 verdes).
- **SC-005**: O fluxo `09` em `docs/front/` permite ao front montar a área "Minha empresa" sem consultar o código.

## Assumptions

- Base da 001 a 004 implementada e na `main` (casos de uso de acessos do staff, `conta-web` com `backoffice.acessos`, revogação de sessões, `AcessoRevogado`, auditoria).
- O front da área "Minha empresa" é outro projeto e ainda não existe; os testes usam tokens do `conta-web` emitidos pelo próprio servidor de teste.
- Não há catálogo de planos; `MaxUsuarios` não existe na licença (FR-017).
- O Gerente e o Administrador usam a sessão privilegiada da 003 (2FA, ocioso de 30 min, máximo de 12 h); nada muda nisso.
- Nenhum pacote novo previsto; se o plano precisar de um, vai para aprovação do Lucas (Art. IX).

## Perguntas abertas

1. **Q1 — Chave do staff (`X-Chave-Staff`).** A 003 decidiu que a 005 a remove [Lucas]. Hoje, porém, o staff só opera a homologação pela chave (Scalar), porque o painel ainda não tem login: sem ela, para pegar um token do `backoffice-web` é preciso o fluxo do navegador com a tela de login do front.
   - A: remover agora, como decidido (a homologação fica sem operação pelo staff até o front do painel ter login).
   - **B (recomendada)**: manter em Development, Testes e Staging até o painel ter login e remover numa mudança pequena e própria quando ele entrar; em Production continua sem valer.
   - C: remover só de Staging e manter em Development e Testes.
2. **Q2 — O Gerente vê o e-mail dos colaboradores?**
   - **A (recomendada)**: vê completo, como o Administrador. Ele cria o colaborador com e-mail e reenvia o convite; com o e-mail mascarado, não teria como conferir um erro de digitação. Só vê colaboradores das unidades dele.
   - B: vê mascarado (`c•••@exemplo.com.br`); só o Administrador vê completo.
3. **Q3 — O Gerente libera produtos (CRM, Bot) para os colaboradores dele?**
   - **A (recomendada)**: sim, dentro dos produtos com licença não cancelada. É o dia a dia da loja; o limite de usuários, quando existir (007), segura o abuso.
   - B: não; só o Administrador libera produtos, e o Gerente cria o colaborador sem produto.
4. **Q4 — Administrador e Gerente podem mexer no próprio acesso pela "Minha empresa"?**
   - **A (recomendada)**: não: alterar, desativar, reativar, senha provisória e reenviar convite do próprio acesso → 403 `CARGO_NAO_PERMITIDO`. A senha se troca pelo fluxo da 003; um Administrador muda o outro. Evita se trancar fora por engano.
   - B: pode, com as regras gerais (o último Administrador continua protegido).

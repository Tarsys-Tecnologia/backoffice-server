# Feature Specification: Modo suporte do staff

**Feature Branch**: `006-modo-suporte-staff`

**Created**: 2026-12-06

**Status**: Aprovada no G1 em 2026-12-06 (Lucas: "as seis recomendadas", Q1–Q6 A)

**Input**: User description: "Feature 006 do roadmap (docs/produto/roadmap-features.md): modo suporte do staff. Entra: sessão de suporte com motivo e prazo, parâmetro `suporte_sessao_id` no authorize, token com `act`, registro das sessões (visão §7.6). Pronto quando: o staff abre uma sessão de suporte no Bot do piloto, recebe um token com `tenant_id` do cliente e `act` com a identidade dele, e a sessão expira no prazo. Escrever em português, decisões marcadas [Lucas], [Proposta] ou [Builder], perguntas abertas numeradas com recomendação; seção de fluxos para o front."

Legenda: **[Lucas]** = decidido pelo Lucas. **[Proposta]** = decisão do Claude, aceita até ser contestada. **[Builder]** = a critério de quem implementa. **[Lucas, 06/12, Qn]** = resposta do Lucas à pergunta n do G1.

## Contexto

O staff da Tarsys precisa entrar no CRM ou no Bot de um cliente para ajudar ou corrigir algo. Hoje ele não consegue: o acesso dele é da empresa `TARSYS` e só tem o produto `BACKOFFICE` (o authorize recusa o staff no `crm-web` e no `bot-web`, spec 003). A alternativa sem regra seria senha compartilhada ou um acesso criado dentro do cliente, sem prazo e sem rastro ([ADR-0011](../../docs/adr/0011-modo-suporte-do-staff-com-claim-act.md)).

Esta feature cria o **modo suporte**:

1. **Sessão de suporte**: o staff, já logado no Backoffice (com 2FA), abre uma sessão para uma empresa e um produto, com **motivo obrigatório**. Ela vale por `auth.suporte.duracaoMinutos` (padrão 60, faixa 15–240) e pode ser encerrada antes.
2. **Entrada no produto**: o front do produto inicia o login com o parâmetro `suporte_sessao_id`. O authorize confere a sessão de login do staff e a sessão de suporte ativa e emite um token do produto com o `tenant_id` do cliente, `cargo = Administrador`, `unidades = "*"` e a claim `act` com a identidade do staff (RFC 8693).
3. **Prazo**: nenhum token de suporte vale além do fim da sessão de suporte.
4. **Registro**: o Backoffice guarda toda sessão (quem, empresa, produto, motivo, início, fim e como terminou) e o staff consulta esse registro.

Quem usa: o staff da Tarsys (painel do staff, cliente `backoffice-web`). Quem é afetado: o CRM e o Bot, que recebem tokens com `act` (o contrato já prevê a claim desde a 003, `docs/contratos/token.md`), e o cliente, que vê no produto o que a Tarsys fez (a auditoria com `act` é do produto).

## Clarifications

### Session 2026-12-06

Decisões já tomadas em documentos aprovados e só aplicadas aqui:

- O staff entra no Backoffice com o próprio acesso (empresa `TARSYS`, 2FA obrigatório) e abre uma sessão de suporte `{ empresaId, produto, motivo }`, com motivo obrigatório, duração `auth.suporte.duracaoMinutos` e encerramento antecipado. [Proposta, do pacote — visão §7.6, ADR-0011]
- O front do produto inicia o login com `suporte_sessao_id`; o token leva `tenant_id` do cliente, `cargo = Administrador`, `unidades = "*"` e `act` = `{ sub, name, suporte_id }`. [Proposta, do pacote — visão §7.4 e §7.6, `docs/contratos/token.md`]
- O `sub` do token de suporte é o `AcessoId` do próprio staff; o produto cria o usuário local marcado como suporte ("<nome> (Suporte Tarsys)"), que não conta para `MaxUsuarios`. [Proposta — visão §7.6]
- Duração padrão de 60 minutos, faixa 15–240, parâmetro `auth.suporte.duracaoMinutos` (já em seed desde a 001, só o staff altera). [Lucas, 26/11 — ADR-0010]
- A tela para o cliente ver as sessões de suporte fica para depois (previsto, sem número). [Proposta — visão §7.6, roadmap]
- A chave provisória `X-Chave-Staff` continua em Development, Testes e Staging até o painel do staff ter login. [Lucas, 06/12 — spec 005, Q1]

Respostas do Lucas em 2026-12-06 ("as seis recomendadas"):

- Q1: Em quais clientes o modo suporte vale? → A: só nos produtos, `crm-web` e `bot-web`; no `conta-web` e no `backoffice-web`, `suporte_sessao_id` → `access_denied`. [Lucas, 06/12] (FR-003, FR-008)
- Q2: Encerrar antes do prazo derruba o token já emitido? → A: sim. O encerramento manual ou por revogação do acesso do staff revoga os refresh tokens da sessão e publica `AcessoRevogado` v1 com o motivo novo `SuporteEncerrado` (aditivo). [Lucas, 06/12] (FR-014, FR-015, FR-023)
- Q3: Quantas sessões ativas por staff? → A: uma por empresa e produto; outra igual → 409 `CONFLITO` com o id da ativa. [Lucas, 06/12] (FR-004)
- Q4: Quem encerra? → A: qualquer staff, com registro de quem encerrou. [Lucas, 06/12] (FR-005)
- Q5: Como o painel leva ao produto? → A: o Backoffice tem por configuração o endereço da rota de entrada de suporte de cada produto e devolve `urlEntrada` ao abrir a sessão; o front do produto inicia o authorize. [Lucas, 06/12] (US1)
- Q6: Empresa desativada ou licença cancelada barram o suporte? → A: sim, mesma regra do login normal (suspensa ou vencida entra). [Lucas, 06/12] (FR-009)
- Nota aceita junto: a credencial de integração por empresa fica fora da 006; o texto do `token.md` que a atribui à 006 é corrigido na implementação para "previsto, sem número". [Lucas, 06/12]

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Staff entra no produto de um cliente com motivo e prazo (Priority: P1)

Uma atendente da Tarsys recebe um chamado do piloto: "o Bot não está mandando a campanha". Ela está logada no painel do staff. Escolhe a empresa, o produto Bot, escreve o motivo ("chamado 123: campanha parada") e abre a sessão de suporte. O painel a leva ao front do Bot, que passa pelo login único sem pedir senha de novo (ela já está logada em `login.tarsys.com.br`) e recebe um token do Bot para aquela empresa, como Administradora, com uma faixa "Modo suporte Tarsys — <nome dela>".

**Why this priority**: é o "Pronto quando" e o motivo da feature: sem isso, o suporte do piloto vira senha compartilhada.

**Independent Test**: com o staff logado (código do e-mail), abrir a sessão para a empresa do piloto no `TARSYSBOT`, iniciar o authorize do `bot-web` com `suporte_sessao_id` no mesmo navegador, trocar o código e validar o token só com o JWKS.

**Acceptance Scenarios**:

1. **Given** um staff logado no `backoffice-web`, **When** ele abre uma sessão de suporte com empresa, produto e motivo válidos, **Then** recebe `201` com o id da sessão, o início, o fim previsto (início + `auth.suporte.duracaoMinutos`) e o endereço de entrada do produto [Lucas, 06/12, Q5].
2. **Given** uma sessão de suporte ativa e a sessão de login do mesmo staff no navegador, **When** o front do produto chama o authorize com `suporte_sessao_id`, **Then** o token emitido tem `aud` do produto, `tenant_id` da empresa cliente, `sub` = `AcessoId` do staff, `cargo = Administrador`, `unidades = "*"` e `act = { sub, name, suporte_id }`.
3. **Given** a sessão aberta, **When** o staff renova o token pelo refresh, **Then** o novo token tem as mesmas claims de suporte.
4. **Given** um motivo vazio ou só com espaços, **When** o staff tenta abrir a sessão, **Then** recebe 400 `VALIDACAO` e nada é gravado.

---

### User Story 2 - A sessão de suporte acaba no prazo ou quando o staff encerra (Priority: P1)

Passados os 60 minutos, a atendente não consegue mais renovar o token do Bot nem entrar de novo com aquele id. Se resolver antes, ela encerra a sessão no painel, e o Bot deixa de aceitar o token dela.

**Why this priority**: o prazo é o que separa o modo suporte de um acesso permanente ao cliente (Art. II).

**Independent Test**: abrir a sessão, emitir o token, avançar o relógio além do fim e conferir que o access token emitido não passa do fim, que a renovação é recusada e que um novo authorize com o mesmo id é recusado; repetir encerrando antes do prazo.

**Acceptance Scenarios**:

1. **Given** uma sessão de suporte que termina em T, **When** um token de suporte é emitido perto de T, **Then** o `exp` do access token não passa de T. [Proposta]
2. **Given** uma sessão vencida, **When** o front tenta renovar o token de suporte, **Then** recebe `invalid_grant`; **When** tenta um novo authorize com o mesmo `suporte_sessao_id`, **Then** recebe `error=access_denied`.
3. **Given** uma sessão ativa, **When** o staff a encerra, **Then** ela fica `Encerrada` com data e autor do encerramento, os refresh tokens de suporte daquela sessão são revogados e o produto recebe `AcessoRevogado` para o `sub` do staff naquela empresa [Lucas, 06/12, Q2].
4. **Given** uma sessão já encerrada ou vencida, **When** alguém tenta encerrá-la de novo, **Then** recebe 409 `CONFLITO`.

---

### User Story 3 - Registro das sessões de suporte (Priority: P2)

O sócio quer saber quem entrou no Bot do piloto na última semana e por quê. No painel do staff ele lista as sessões de suporte filtrando pela empresa e vê quem abriu, o produto, o motivo, quando começou, quando terminou e como terminou.

**Why this priority**: o registro é a prestação de contas do modo suporte e a base da futura tela do cliente; sem ele o motivo não serve para nada.

**Independent Test**: abrir, encerrar e deixar vencer sessões de dois staffs em duas empresas; listar com cada filtro e conferir os campos e a situação calculada.

**Acceptance Scenarios**:

1. **Given** sessões de várias empresas, **When** o staff lista filtrando por empresa, **Then** só vêm as sessões daquela empresa, das mais recentes para as mais antigas, paginadas, com `total`.
2. **Given** uma sessão cujo fim previsto já passou sem encerramento, **When** ela aparece na lista ou no detalhe, **Then** a situação é `Expirada` e o fim é o fim previsto.
3. **Given** um token de outro cliente (Administrador do `conta-web`, token de produto, `crm-api`), **When** chama qualquer rota de sessões de suporte, **Then** recebe 403 `PROIBIDO`.

---

### User Story 4 - Recusas no authorize de suporte (Priority: P1)

Ninguém além do staff que abriu a sessão consegue usá-la, e ela só serve para a empresa e o produto dela.

**Why this priority**: é a barreira de segurança: o `suporte_sessao_id` vai na URL do navegador e não pode virar um passe para qualquer um.

**Independent Test**: para cada recusa, iniciar o authorize com `suporte_sessao_id` e conferir `error=access_denied`, sem token emitido e com o motivo no registro de autenticação.

**Acceptance Scenarios**:

1. **Given** uma sessão de suporte do staff A, **When** o staff B (ou um cliente) logado no navegador usa o id dela, **Then** `access_denied`.
2. **Given** uma sessão para o `TARSYSBOT`, **When** o `crm-web` pede o authorize com esse id, **Then** `access_denied`.
3. **Given** um id inexistente, vencido ou encerrado, **When** o authorize é pedido, **Then** `access_denied`.
4. **Given** a empresa cliente desativada, ou sem licença não cancelada do produto, **When** o authorize de suporte é pedido, **Then** `access_denied` (mesma regra do login normal, visão §7.3) [Lucas, 06/12, Q6].
5. **Given** o `suporte_sessao_id` num cliente que não é de produto (`backoffice-web`, `conta-web`), **When** o authorize é pedido, **Then** `access_denied` [Lucas, 06/12, Q1].

---

### Edge Cases

- **Staff sem sessão de login no navegador**: o authorize com `suporte_sessao_id` segue o fluxo normal (redireciona para o front de login); depois do login (com 2FA), a conferência da sessão de suporte acontece.
- **Sessão de login do staff vence antes da sessão de suporte** (ocioso de 30 min da sessão privilegiada): a renovação do token de suporte falha como qualquer renovação; o staff entra de novo e, se a sessão de suporte ainda estiver ativa, volta ao produto com o mesmo id.
- **Staff sai (`/connect/logout`)**: como na 003, os refresh tokens de todos os produtos da sessão de login caem, inclusive os de suporte; a sessão de suporte continua ativa até o prazo ou o encerramento.
- **Staff desativado ou alterado com sessão de suporte ativa**: as sessões ativas dele são encerradas na hora, com o mesmo efeito do encerramento manual (US2, cenário 3). [Lucas, 06/12, Q2]
- **Empresa cliente desativada ou licença cancelada no meio da sessão**: a renovação e novos authorizes são recusados; o produto já bloqueia pela configuração (004). A sessão de suporte não é encerrada automaticamente e vence no prazo. [Proposta]
- **Abrir de novo para a mesma empresa e produto com uma sessão ainda ativa**: 409 `CONFLITO` com o id da sessão ativa no `detail`, para o painel reaproveitá-la ou encerrá-la. [Lucas, 06/12, Q3]
- **Empresa `TARSYS` como alvo, ou produto `BACKOFFICE`**: 400 `VALIDACAO` (o modo suporte é para empresas clientes, nos produtos CRM e Bot).
- **Empresa inexistente**: 404 `NAO_ENCONTRADO`.
- **Mudança de `auth.suporte.duracaoMinutos` com sessões abertas**: não muda o fim das sessões já abertas; vale para as próximas.
- **Chave provisória `X-Chave-Staff`**: não abre sessão de suporte (403 `PROIBIDO`), porque não identifica uma pessoa para o `act`. Lista e consulta continuam aceitando a chave fora de Production, como o resto da API do staff. [Proposta]
- **Relógio**: a situação `Expirada` é calculada (fim previsto ≤ agora); nenhum processo de fundo precisa rodar para a sessão vencer. [Proposta]

## Requirements *(mandatory)*

### Functional Requirements

**Sessão de suporte**

- **FR-001**: O staff (token do `backoffice-web` com cargo `StaffTarsys`) MUST poder abrir uma sessão de suporte com `empresaId`, `produto` (`CRM` ou `TARSYSBOT`) e `motivo` (obrigatório, 10 a 500 caracteres depois de tirar os espaços das pontas [Proposta]). (visão §7.6)
- **FR-002**: A sessão MUST guardar o acesso do staff, o nome dele no momento da abertura, a empresa, o produto, o motivo, o início e o fim previsto (início + `auth.suporte.duracaoMinutos` lido do Sistema na abertura). O staff não escolhe nem prorroga o prazo: para continuar, abre outra sessão. [Proposta]
- **FR-003**: Abrir sessão MUST exigir empresa cliente existente (não `TARSYS`) e produto `CRM` ou `TARSYSBOT`; empresa inexistente → 404 `NAO_ENCONTRADO`; empresa `TARSYS` ou outro produto → 400 `VALIDACAO`. [Lucas, 06/12, Q1]
- **FR-004**: Abrir sessão com outra sessão ativa do mesmo staff para a mesma empresa e produto MUST responder 409 `CONFLITO` com o id da ativa no `detail`. Sessões do mesmo staff para empresas ou produtos diferentes podem coexistir. [Lucas, 06/12, Q3]
- **FR-005**: Qualquer staff MUST poder encerrar uma sessão ativa antes do prazo; o encerramento grava data e acesso de quem encerrou. Sessão já encerrada ou vencida → 409 `CONFLITO`. [Lucas, 06/12, Q4]
- **FR-006**: A situação de uma sessão MUST ser `Ativa` (sem encerramento e fim previsto no futuro), `Encerrada` (encerrada antes do prazo, com o motivo do encerramento: `Manual` ou `AcessoDoStaffRevogado`) ou `Expirada` (fim previsto passou sem encerramento), calculada no momento da leitura.
- **FR-007**: A chave provisória `X-Chave-Staff` MUST NOT abrir sessão de suporte (403 `PROIBIDO`). [Proposta]

**Authorize e token de suporte**

- **FR-008**: O authorize dos clientes de produto (`crm-web`, `bot-web`) MUST aceitar o parâmetro opcional `suporte_sessao_id`. Sem ele, nada muda em relação à 003. Com ele em `backoffice-web` ou `conta-web` → `access_denied`. [Lucas, 06/12, Q1]
- **FR-009**: Com `suporte_sessao_id`, o authorize MUST emitir o código só se, ao mesmo tempo: a sessão de login do navegador estiver concluída e ativa (regras da 003) e for de um acesso `StaffTarsys` ativo; a sessão de suporte existir, estiver `Ativa` e for **desse** staff; o produto do cliente OIDC for o da sessão de suporte; a empresa cliente estiver ativa e tiver licença não cancelada do produto (suspensa ou vencida entra; o produto aplica somente leitura). Qualquer falha → `error=access_denied`, sem dizer qual regra falhou, e o motivo vai para o registro de autenticação. [Lucas, 06/12, Q6]
- **FR-010**: O token de suporte (access e id token) MUST ter: `aud` do produto; `sub` = `AcessoId` do staff; `pessoa_id`, `name` e `preferred_username` do staff; `tenant_id` = empresa cliente; `cargo = Administrador`; `unidades = "*"`; `amr` da sessão de login do staff; `act = { "sub": <AcessoId do staff>, "name": <nome do staff>, "suporte_id": <id da sessão de suporte> }`. (`docs/contratos/token.md`)
- **FR-011**: O `exp` do access token de suporte MUST ser o menor entre a validade normal (`auth.tokenAcesso.minutos`) e o fim previsto da sessão de suporte; a validade do refresh token de suporte também MUST NOT passar desse fim. [Proposta]
- **FR-012**: Cada renovação de um token de suporte MUST conferir de novo a sessão de suporte (FR-009); sessão encerrada ou vencida → `invalid_grant`. A renovação conta como atividade da sessão de login do staff, como na 003.
- **FR-013**: Os produtos liberados no acesso do staff (`BACKOFFICE`) e o `MaxUsuarios` do cliente MUST NOT ser conferidos no authorize de suporte; o que vale é o produto da sessão de suporte e a licença da empresa cliente.

**Encerramento e revogação**

- **FR-014**: Ao encerrar uma sessão antes do prazo (manual ou por FR-015), o Backoffice MUST revogar os refresh tokens emitidos naquela sessão de suporte e publicar `AcessoRevogado` v1 para o produto da sessão, com `tenantId` = empresa cliente, `acessoId` = `AcessoId` do staff e `motivo = "SuporteEncerrado"` (valor novo, aditivo). O produto passa a recusar os tokens de suporte já emitidos (regra do `iat < revogadoEm`). [Lucas, 06/12, Q2]
- **FR-015**: Desativar o acesso do staff, alterá-lo ou trocar a senha dele (casos que já revogam as sessões na 004) MUST encerrar as sessões de suporte ativas dele, com motivo `AcessoDoStaffRevogado`, com o efeito do FR-014. [Lucas, 06/12, Q2]
- **FR-016**: A sessão de suporte que vence no prazo MUST NOT gerar evento: os tokens já não passam do fim (FR-011). [Proposta]

**Registro e consulta**

- **FR-017**: `GET /api/v1/suporte/sessoes` (staff) MUST listar as sessões com filtros por empresa, staff, produto e situação, paginação (`pagina` ≥ 1, `tamanhoPagina` 1–100, padrão 50), ordem do início mais recente para o mais antigo, e `total`. Cada item traz `id`, `empresa` (`id`, `codigo`, `nome`), `produto`, `staff` (`id`, `nome`), `motivo`, `iniciadaEm`, `fimPrevisto`, `encerradaEm`, `encerradaPor` (`id`, `nome`, ou nulo), `motivoEncerramento` e `situacao`.
- **FR-018**: `GET /api/v1/suporte/sessoes/{id}` MUST devolver um item como o da lista; inexistente → 404 `NAO_ENCONTRADO`.
- **FR-019**: As sessões de suporte MUST ser guardadas sem prazo de expurgo nesta feature (a retenção entra com a política de LGPD, se vier). [Proposta]
- **FR-020**: Abrir, encerrar, cada entrada no produto (authorize de suporte; renovações não) e cada recusa do authorize de suporte MUST entrar no registro de autenticação (visão §7.7: "entrada e saída de modo suporte"), com o id da sessão de suporte, a empresa cliente e o staff; abrir e encerrar também entram na auditoria, como toda ação do staff (Art. II).
- **FR-021**: As rotas de sessões de suporte MUST aceitar só o staff (política do staff da 003); outro token → 403 `PROIBIDO`; sem token → 401 `NAO_AUTORIZADO`.

**Contrato e testes**

- **FR-022**: O contrato OpenAPI das rotas de suporte MUST ficar em `specs/006-modo-suporte-staff/contracts/` e um teste MUST conferir rotas e métodos contra o OpenAPI gerado (como na 004 e na 005).
- **FR-023**: `docs/contratos/token.md` MUST passar a descrever o token de suporte como definido (FR-010, FR-011) e `AcessoRevogado.v1.schema.json` MUST ganhar o motivo `SuporteEncerrado` (FR-014), com teste de contrato do token de suporte e do evento. [Lucas, 06/12, Q2]
- **FR-024**: Um teste de ponta a ponta MUST provar o "Pronto quando": o staff (com 2FA) abre uma sessão de suporte para a empresa do piloto no `TARSYSBOT`; o authorize do `bot-web` com `suporte_sessao_id` emite um token que um teste valida só com o JWKS, com `tenant_id` da empresa e `act` do staff; passado o prazo, a renovação dá `invalid_grant`, um novo authorize com o mesmo id dá `access_denied` e a sessão aparece como `Expirada`.
- **FR-025**: Testes de segurança MUST cobrir cada recusa do FR-009 (outro staff, cliente comum, outro produto, sessão vencida ou encerrada, empresa desativada, licença cancelada, cliente `backoffice-web`/`conta-web`) e as rotas de sessões com tokens que não são do staff. (Art. II)

### Key Entities

- **SessaoSuporte** (`identidade`, tabela nova prevista na visão §11): `Id`, acesso do staff (`StaffAcessoId`), nome do staff na abertura, `EmpresaId` (sem FK entre schemas, como na 003), `Produto`, `Motivo`, `IniciadaEm`, `FimPrevisto`, `EncerradaEm`, `EncerradaPor` (acesso), `MotivoEncerramento` (`Manual`, `AcessoDoStaffRevogado`). A situação é calculada (FR-006).
- **Sessão de login** (`identidade`, já existe): a do staff, que continua sendo a base do token; a sessão de suporte fica ligada à autorização OIDC dos tokens de suporte para conferência na renovação [Builder: como guardar o vínculo].
- **RegistroAutenticacao** (já existe): ganha os eventos de suporte (abertura, encerramento, token de suporte emitido, authorize de suporte recusado).
- **Empresa, Licença** (`gestao`, já existem): só leitura, pela consulta entre módulos da 003.

## Backoffice Tarsys — Impacto na plataforma *(mandatory)*

- **Feature do roadmap**: [006 — Modo suporte do staff](../../docs/produto/roadmap-features.md)
- **Módulo(s) afetado(s)**: Identidade (sessão de suporte, authorize e emissão do token, registro de autenticação, encerramento ao revogar o acesso do staff). Gestao só é lida (empresa, licença). Comum: `AcessoRevogado` pela outbox da 004.
- **Quem usa**: staff da Tarsys (painel do staff); o token resultante é usado no front do CRM e do Bot.
- **Parâmetros novos**: nenhum. Usa `auth.suporte.duracaoMinutos` (seed da 001, padrão 60, faixa 15–240, só o staff altera).
- **Contratos com os produtos** (`docs/contratos/`): `token.md` (token de suporte definido: claims, `exp` limitado ao fim da sessão); `AcessoRevogado` v1 com o motivo novo `SuporteEncerrado` (aditivo, Q2). Avisar CRM e Bot: **sim** — (1) aceitar `act` e criar o usuário local de suporte (já descrito em `token.md`, passo 6); (2) aceitar o motivo `SuporteEncerrado`; (3) o front do produto precisa de uma rota de entrada de suporte que inicie o authorize com `suporte_sessao_id` (Q5).
- **Impacto em outras empresas**: nenhum. Cada sessão é de uma empresa e um produto; o token tem o `tenant_id` dela; o authorize confere que a sessão é do staff logado (FR-009, teste FR-025).
- **Serve para todos os clientes e produtos?** Sim, para toda empresa cliente nos produtos CRM e Bot (Art. I).
- **Segurança e LGPD**: o staff só entra num cliente com motivo, prazo e registro; o cliente vê no produto o que foi feito (auditoria com `act`, responsabilidade do produto); o `suporte_sessao_id` na URL não serve para ninguém além do staff que abriu a sessão (FR-009); a chave provisória não abre sessão (FR-007); o motivo é texto livre do staff e não deve conter dados pessoais do cliente além do necessário (orientação no fluxo do front).

## Fluxos para o front *(mandatory)*

Painel do staff (front ainda não existe) e fronts do CRM e do Bot (outros repositórios). Os arquivos serão escritos na implementação; esta tabela diz o que muda:

| Fluxo | Arquivo em `docs/front/` | Novo ou alterado | O que muda para o front |
|---|---|---|---|
| Modo suporte | `15-modo-suporte-staff.md` | novo | Painel: abrir sessão (empresa, produto, motivo), lista e detalhe, encerrar, tratar 409 com a sessão ativa, ir ao produto pelo endereço de entrada (Q5). Front do produto: rota de entrada de suporte que inicia o authorize com `suporte_sessao_id`, faixa "Modo suporte Tarsys — <act.name>", fim da sessão (renovação recusada → aviso e volta ao painel) |
| Entrar num produto (OIDC) | `01-entrar-num-produto-oidc.md` | alterado | Parâmetro opcional `suporte_sessao_id` no authorize e as recusas (`access_denied`) próprias do suporte |
| Renovação do token | `07-renovacao-do-token-e-sessao.md` | alterado | Token de suporte: `exp` nunca passa do fim da sessão de suporte; `invalid_grant` ao vencer ou ao encerrar |
| Referência comum | `00-referencia-comum.md` | alterado | Claim `act` passa de "fluxo da 006" para definida, com link para o 15 |
| Índice | `README.md` | alterado | Inclui o 15; tira "modo suporte" de "Ainda sem arquivo" |

- **Detalhes ainda abertos para o front**: o caminho exato da rota de entrada de suporte de cada produto (combinado com o CRM e o Bot e posto na configuração do Backoffice, Q5) e o texto exato da faixa no produto (do front de cada produto).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: O "Pronto quando" passa num teste automatizado de ponta a ponta (FR-024).
- **SC-002**: Nenhum token de suporte é aceito depois do fim da sessão: o `exp` de 100% dos tokens de suporte emitidos nos testes é ≤ fim previsto, e depois do encerramento antecipado o produto recebe `AcessoRevogado` antes de o staff conseguir outra renovação.
- **SC-003**: 100% das recusas do authorize de suporte (FR-009) têm teste e nenhuma emite código ou token (FR-025).
- **SC-004**: Toda sessão aberta nos testes aparece no registro com motivo, início, fim e situação corretos (FR-017, FR-018).
- **SC-005**: O login normal dos produtos não muda: os testes da 003, 004 e 005 continuam verdes.
- **SC-006**: O fluxo `15` em `docs/front/` permite ao painel e aos fronts dos produtos implementar o modo suporte sem consultar o código.

## Assumptions

- Base da 001 a 005 implementada e na `main` (04fb42e): login do staff no `backoffice-web` com 2FA, authorize e emissão de token da 003, `AcessoRevogado` e revogação de sessões da 004, parâmetro `auth.suporte.duracaoMinutos` em seed.
- O painel do staff e os fronts do CRM e do Bot são outros projetos; os testes usam o fluxo real de login (navegador + front de login + código do e-mail + PKCE) com os clientes `backoffice-web` e `bot-web` do servidor de teste.
- O staff usa a sessão privilegiada da 003 (2FA, ocioso de 30 min, máximo de 12 h); nada muda nisso.
- O produto (CRM, Bot) é quem grava o `act` na própria auditoria e cria o usuário local de suporte (`token.md`, passo 6); o Backoffice não verifica isso.
- A "credencial de integração por empresa" que o `token.md` hoje atribui à spec 006 não faz parte do modo suporte e fica fora desta feature [Lucas, 06/12]; o texto do `token.md` é corrigido na implementação.
- Nenhum pacote novo previsto; se o plano precisar de um, vai para aprovação do Lucas (Art. IX).

## Perguntas abertas

Nenhuma. As Q1–Q6 foram respondidas no G1 (ver Clarifications).

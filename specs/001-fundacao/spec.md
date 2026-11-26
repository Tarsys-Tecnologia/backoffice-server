# Feature Specification: Fundação do Backoffice

**Feature Branch**: `001-fundacao`

**Created**: 2026-11-26

**Status**: Aprovada no G1 em 2026-11-26 (Lucas)

**Input**: User description: "Feature 001 do roadmap (docs/produto/roadmap-features.md): solução e projetos, pipeline CQRS, auditoria, outbox com webhook assinado, envio de e-mail, catálogo mínimo de parâmetros com os auth.* em seed, observabilidade, base de testes e CI. Não entra login nem cadastro de empresa."

Legenda: **[Lucas]** = decidido pelo Lucas. **[Proposta]** = decisão do Claude, aceita até ser contestada. **[Builder]** = a critério de quem implementa.

## Contexto

O Backoffice ainda não tem código. As features 002 (cadastro mínimo do staff), 003 (login único, entrega principal de dezembro) e 004 (contrato com os produtos) precisam de uma base comum já pronta e testada: o caminho de um pedido até o banco (validação, transação, auditoria), a entrega confiável de eventos para o CRM e o Bot, o envio de e-mail e a leitura de parâmetros. Esta feature entrega só essa base, sem nenhuma regra de login ou de cadastro ([visão §3, §5, §10, §11](../../docs/produto/visao-e-arquitetura.md); constituição Art. I–XII).

Os "usuários" desta feature são quem constrói as próximas (a equipe e os agentes), o staff que vai operar o serviço, e os produtos que recebem os eventos.

## Clarifications

### Session 2026-11-26

- Q: O Backoffice vai rodar com mais de uma cópia da API ao mesmo tempo em produção? → A: Uma cópia no MVP, mas o worker de webhooks já é seguro para várias (trava no banco + teste com dois workers), pensando no deploy sem queda (versão nova e antiga rodando juntas por alguns segundos). [Lucas] (FR-012)
- Q: O e-mail é enviado na hora ou por uma fila com novas tentativas? → A: Misto: o código do 2FA vai na hora (falha aparece na tela); convite, redefinição e avisos vão pela outbox, com novas tentativas. [Lucas] (FR-016a)
- Q: Por quanto tempo guardar eventos entregues, auditoria e registro de logins? → A: Outbox `Entregue` apagada após 30 dias por limpeza automática na 001; `Falhou` fica até tratar; auditoria e registro de autenticação no mínimo 6 meses (Marco Civil, art. 15), prazo final antes do piloto. [Lucas] (FR-012a, FR-012b)
- Q: Quando um evento ou e-mail falha de vez, como a Tarsys fica sabendo e reenvia? → A: Na 001, log de erro + métrica de eventos `Falhou`; reenvio manual por endpoint do staff na 004. [Lucas] (FR-011a)
- Q: Que banco a API usa no desenvolvimento local? → A: Postgres em container por um `docker-compose.yml` de desenvolvimento no repositório, com um servidor de e-mail de teste. [Lucas] (FR-027a)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Um caso de uso atravessa o pipeline e deixa rastro (Priority: P1)

Quem implementa a feature 002 escreve um caso de uso de escrita (Command) e um de leitura (Query) seguindo um modelo único: o pedido chega a um controller fino, é validado, roda numa transação, e toda alteração de dado fica auditada sem o handler precisar lembrar disso. Erros esperados saem com um `code` estável do catálogo; erros inesperados saem como `ERRO_INTERNO`, sem detalhe interno.

**Why this priority**: tudo o que vem depois (cadastro, login, gestão de acessos) é escrito em cima desse caminho. Sem ele, cada feature reinventa validação, transação e auditoria.

**Independent Test**: um command de exemplo, que existe só no projeto de testes, é enviado pela API e verificado de ponta a ponta contra um Postgres real em container.

**Acceptance Scenarios**:

1. **Given** um command de exemplo válido, **When** ele é enviado à API, **Then** a resposta é de sucesso, o dado é gravado e existe um registro de auditoria com quem, quando, entidade, ação, antes e depois.
2. **Given** um command de exemplo com campo inválido, **When** ele é enviado, **Then** a resposta é 400 `VALIDACAO` com `errors` por campo e `correlationId`, e nada é gravado (nem o dado nem a auditoria).
3. **Given** um handler que lança uma exceção inesperada, **When** o command é enviado, **Then** a resposta é 500 `ERRO_INTERNO` sem stack trace, a transação é desfeita e o erro aparece no log com o `correlationId` da resposta.
4. **Given** uma query de exemplo, **When** ela é executada, **Then** ela lê sem rastrear alterações e não grava auditoria.
5. **Given** um pedido que chega com `X-Correlation-Id`, **When** ele é processado, **Then** o mesmo valor aparece na resposta, nos logs e no registro de auditoria; sem o header, um valor novo é gerado.

---

### User Story 2 - Um evento chega ao produto, assinado, mesmo se o produto cair (Priority: P1)

Quando um caso de uso grava um evento para o CRM ou o Bot, o evento fica guardado junto com a alteração e é entregue depois por um processo em segundo plano, assinado com HMAC no formato do transporte do CRM. Se o produto estiver fora do ar, a entrega é repetida no intervalo combinado; um erro de contrato não é repetido.

**Why this priority**: `TenantProvisionado`, `ConfiguracaoTenantAlterada` e `AcessoRevogado` (feature 004) dependem disso, e a desativação imediata de um acesso (ADR-0004) depende de o evento chegar.

**Independent Test**: um receptor de teste que valida a assinatura como o CRM valida recebe o evento gravado pelo command de exemplo.

**Acceptance Scenarios**:

1. **Given** um command que grava um evento, **When** a transação confirma, **Then** o evento está na outbox, e o worker o entrega ao destino com os headers `X-Tarsys-Event-Id`, `X-Tarsys-Event-Type`, `X-Tarsys-Timestamp`, `X-Tarsys-Signature` e `X-Correlation-Id`, e o receptor de teste valida a assinatura.
2. **Given** um command que grava um evento e depois falha, **When** a transação é desfeita, **Then** nenhum evento fica na outbox.
3. **Given** um destino que responde 5xx, 408, 429 ou não responde em 10 s, **When** o worker tenta entregar, **Then** a entrega é repetida após 1 min, 5 min, 15 min, 1 h e 6 h, e depois da 5ª falha o evento fica `Falhou` com log de erro.
4. **Given** um destino que responde 4xx (exceto 408 e 429), **When** o worker entrega, **Then** o evento vai direto para `Falhou`, sem nova tentativa.
5. **Given** dois workers rodando ao mesmo tempo (duas instâncias da API), **When** há eventos pendentes, **Then** cada evento é entregue uma vez por rodada, sem duplicar.

---

### User Story 3 - Regras de sessão lidas como parâmetro, com padrão e sobrescrita por empresa (Priority: P2)

A feature 003 vai ler os tempos de sessão, bloqueio e validade de código como parâmetros `auth.*`. Esta feature entrega o catálogo de definições com esses parâmetros já cadastrados com os padrões da visão §7.5, e a leitura do valor resolvido para uma empresa: se a empresa tem valor próprio, vale ele; senão, vale o padrão do Sistema. Valor fora da faixa é recusado.

**Why this priority**: a 003 depende disso, mas a 002 não.

**Independent Test**: ler `auth.sessao.privilegiada.ociosoMinutos` para uma empresa sem valor (30) e para uma empresa com valor próprio, e tentar gravar um valor fora da faixa.

**Acceptance Scenarios**:

1. **Given** o banco recém-criado, **When** as migrações e o seed rodam, **Then** todas as definições `auth.*` da visão §7.5 existem com padrão, mínimo e máximo, no módulo `BACKOFFICE.AUTH`, com escopos `Sistema | Empresa`.
2. **Given** uma empresa sem valor próprio, **When** o parâmetro é lido para ela, **Then** o valor é o padrão do Sistema.
3. **Given** uma empresa com valor próprio dentro da faixa, **When** o parâmetro é lido, **Then** o valor é o da empresa.
4. **Given** um valor fora do mínimo e máximo, **When** alguém tenta gravá-lo, **Then** a gravação é recusada com 422 `PARAMETRO_FORA_DA_FAIXA` (ou o equivalente no `Result`, se ainda não houver endpoint).
5. **Given** o seed rodando de novo sobre um banco que já tem as definições, **When** ele termina, **Then** nada é duplicado e nenhum valor por empresa é alterado.

---

### User Story 4 - E-mail enviado por configuração, sem mudar código (Priority: P2)

A feature 003 envia o código do 2FA, o convite e a redefinição de senha. Esta feature entrega a interface de envio e a implementação configurável: em desenvolvimento, Gmail; em produção, Brevo; trocar é só configuração.

**Why this priority**: a 003 depende disso, mas nada da 001 e da 002 envia e-mail de verdade.

**Independent Test**: um teste de integração envia um e-mail para um servidor SMTP de teste em container e confere remetente, destinatário, assunto e corpo.

**Acceptance Scenarios**:

1. **Given** a configuração apontando para um servidor SMTP, **When** um e-mail é enviado, **Then** ele chega com o remetente configurado.
2. **Given** um envio que falha (servidor fora do ar), **When** o caso de uso tenta enviar, **Then** a falha volta como resultado de erro, é logada sem o conteúdo do e-mail e não derruba a aplicação.
3. **Given** qualquer envio, **When** ele é logado, **Then** o log não tem o corpo do e-mail (que pode conter código ou link de uso único).
4. **Given** um e-mail do tipo "pela fila" e o servidor SMTP fora do ar, **When** o caso de uso termina, **Then** o e-mail fica na outbox e é entregue quando o servidor volta, com as mesmas novas tentativas dos webhooks, e o conteúdo não aparece em texto claro no banco.

---

### User Story 5 - O serviço sobe, se mostra saudável e é verificado a cada PR (Priority: P3)

O staff e a infraestrutura precisam saber se o serviço está no ar e se o banco responde. Cada PR passa por build sem warnings, testes (inclusive com Postgres em container) e testes de arquitetura que impedem um módulo de usar tabelas do outro.

**Why this priority**: necessário antes de qualquer deploy, mas não bloqueia o desenvolvimento das features 002 e 003.

**Independent Test**: subir a API, chamar `/health` e `/health/ready` com o banco no ar e fora do ar, e rodar a CI num PR.

**Acceptance Scenarios**:

1. **Given** a API no ar, **When** `/health` é chamado, **Then** responde saudável sem consultar o banco.
2. **Given** o banco fora do ar, **When** `/health/ready` é chamado, **Then** responde não pronto.
3. **Given** um código no módulo Identidade que referencia uma tabela ou classe de persistência do módulo Gestao, **When** os testes de arquitetura rodam, **Then** eles falham.
4. **Given** um PR, **When** a CI roda, **Then** ela falha se houver warning de compilação, teste quebrado ou pacote com vulnerabilidade conhecida.

### Edge Cases

- O worker cai no meio de uma entrega: ao voltar, o evento é entregue de novo (o receptor é idempotente por `eventId`), nunca perdido.
- O destino de webhook não está configurado para um produto: o evento fica pendente e há log de aviso; não é marcado `Falhou`.
- O relógio do servidor está adiantado ou atrasado: o timestamp da assinatura usa UTC; o receptor tolera 5 minutos (regra do transporte do CRM).
- A auditoria de uma entidade com dado sensível (futuramente, hash de senha ou segredo): o interceptor tem uma forma de excluir campos marcados como sensíveis do "antes e depois".
- Command sem alteração de dado: nenhuma auditoria vazia é gravada.
- Parâmetro pedido que não existe no catálogo: erro de programação (exceção), não um valor padrão silencioso.

## Requirements *(mandatory)*

### Functional Requirements

**Estrutura e pipeline**

- **FR-001**: A solução MUST ter os projetos Api, Application, Domain e Infrastructure, mais UnitTests, IntegrationTests e ArchitectureTests, organizados por módulo (`Identidade`, `Gestao`, `Comum`). Nomes exatos de pastas: **[Builder]**, seguindo o CRM (ADR-0012).
- **FR-002**: Toda requisição de negócio MUST passar por controller fino → dispatcher → pipeline na ordem log → módulo → validação → transação → handler (ADR-0012 → ADR-0004 e ADR-0005 do CRM).
- **FR-003**: Erros esperados MUST sair como `Result` de falha e virar ProblemDetails com `code` do catálogo (`docs/contratos/erros.md`); exceções não tratadas MUST virar 500 `ERRO_INTERNO` sem detalhe interno.
- **FR-004**: Toda resposta e todo log MUST levar o `CorrelationId`, recebido do header `X-Correlation-Id` ou gerado.
- **FR-005**: As rotas de negócio MUST ficar sob `/api/v1`.

**Persistência e auditoria**

- **FR-006**: Cada módulo MUST ter seu próprio contexto de banco e schema (`identidade`, `gestao`), e o transversal fica em `comum`, no banco `tarsys_backoffice`. Sem chave estrangeira entre schemas (Art. III).
- **FR-007**: As migrações MUST ser versionadas, revisadas e só aditivas (Art. VIII).
- **FR-008**: Toda alteração em entidade dos módulos MUST gravar `comum.Auditoria` (quem, `act` quando houver, quando, entidade, id, ação, antes, depois) na mesma transação, por interceptor, sem código no handler. Campos marcados como sensíveis MUST ficar fora do antes e depois.
- **FR-009**: Enquanto não houver login (feature 003), o "quem" da auditoria MUST vir de uma abstração do usuário atual que, sem token, registra "sistema". **[Proposta]**

**Outbox e webhook**

- **FR-010**: Eventos MUST ser gravados em `comum.OutboxMensagem` na mesma transação do Command.
- **FR-011**: Um worker em segundo plano MUST entregar os eventos por HTTP POST no formato do transporte do CRM (headers, HMAC-SHA256 sobre timestamp + corpo bruto, timeout de 10 s, retentativa 1 min / 5 min / 15 min / 1 h / 6 h, `Falhou` depois da 5ª falha ou direto em 4xx que não seja 408 ou 429).
- **FR-012**: Com mais de uma instância rodando (ex.: as duas versões durante um deploy sem queda), cada evento MUST ser pego por um worker só por vez, por trava no banco, com teste de integração com dois workers. O MVP roda uma instância, mas o código já nasce preparado. **[Lucas, 26/11]** Mecanismo exato da trava: **[Builder]**.
- **FR-011a**: Quando um evento ou e-mail vira `Falhou`, o sistema MUST gravar log de erro (tipo, `eventId`, destino, último erro, sem o conteúdo) e expor uma métrica de quantidade de eventos `Falhou`, para o monitoramento. O reenvio manual por endpoint do staff entra na feature 004. **[Lucas, 26/11]**
- **FR-012a**: Uma limpeza automática MUST apagar os eventos `Entregue` da outbox (webhooks e e-mails) depois de 30 dias. Eventos `Falhou` ficam até alguém tratar. **[Lucas, 26/11]** O prazo fica em configuração de infraestrutura, não em parâmetro por empresa. **[Proposta]**
- **FR-012b**: Auditoria e registro de autenticação MUST ser guardados por **no mínimo 6 meses** (Marco Civil da Internet, art. 15). Nesta feature não há limpeza deles; o prazo final e a limpeza são decididos antes do piloto. **[Lucas, 26/11]**
- **FR-013**: O destino de cada produto (URL e referência ao segredo) MUST vir de configuração nesta feature; a tabela `gestao.DestinoWebhook` entra na feature 004. **[Proposta]** O segredo MUST vir de secret de ambiente, nunca do repositório nem do banco em texto claro.

**E-mail**

- **FR-014**: O envio MUST passar pela interface `IEnvioEmail`, com o provedor escolhido por configuração (ADR-0007).
- **FR-015**: Gmail e Brevo MUST ser atendidos pela **mesma implementação SMTP**, mudando só host, porta, usuário e senha (o Brevo oferece SMTP). Assim não entra pacote do Brevo. **[Proposta]**
- **FR-016**: O corpo do e-mail MUST nunca ir para o log.
- **FR-016a**: Envio em dois modos **[Lucas, 26/11]**:
  - **imediato** (código do 2FA): enviado na hora, com a pessoa esperando; se falhar, o caso de uso recebe o erro e a tela pede para tentar de novo;
  - **pela fila** (convite, redefinição de senha, avisos): gravado na outbox na mesma transação do caso de uso e entregue pelo worker, com as mesmas novas tentativas dos webhooks.
  O conteúdo de um e-mail na fila (que pode ter link de uso único) MUST ficar protegido no banco, nunca em texto claro (Art. XI). Mecanismo de proteção: **[Builder]**.

**Parâmetros**

- **FR-017**: MUST existir o catálogo `gestao.ParametroDefinicao` (chave, tipo, padrão, módulo dono, escopos permitidos, descrição, mínimo e máximo ou valores do enum) e `gestao.ParametroValor` (definição, escopo, id do escopo, valor), com os escopos `Sistema` e `Empresa` nesta feature.
- **FR-018**: Todas as definições `auth.*` da visão §7.5 MUST entrar por seed idempotente, com os padrões e faixas de lá, no módulo `BACKOFFICE.AUTH`.
- **FR-019**: A leitura MUST resolver Empresa → Sistema e MUST recusar valor fora da faixa com `PARAMETRO_FORA_DA_FAIXA`.
- **FR-020**: Nesta feature não há endpoint para alterar parâmetro; a gravação existe como caso de uso testado, e o endpoint do staff entra na 002 ou na 007. **[Proposta]**

**Observabilidade, saúde e qualidade**

- **FR-021**: Logs MUST ser estruturados e levar `EmpresaId`, `AcessoId` (quando houver) e `CorrelationId`; nunca senha, código, token, segredo ou corpo de e-mail (Art. X, XI).
- **FR-022**: MUST existir `/health` (sem dependências) e `/health/ready` (com banco).
- **FR-023**: MUST existir traces com OpenTelemetry, com o `CorrelationId` propagado nos webhooks.
- **FR-024**: A build MUST tratar warning como erro, com os analisadores nativos ligados e auditoria de vulnerabilidade de pacotes, como no `Directory.Build.props` do CRM.
- **FR-025**: MUST existir testes de arquitetura que falham quando um módulo referencia a persistência do outro ou quando um controller faz mais do que despachar.
- **FR-026**: MUST existir CI que roda build e todos os testes, inclusive os de integração com Postgres em container, a cada PR. Plataforma: GitHub Actions (o repositório está no GitHub). **[Proposta]**
- **FR-027**: OpenAPI MUST estar disponível fora de produção.
- **FR-027a**: O repositório MUST ter um `docker-compose.yml` de desenvolvimento que sobe o PostgreSQL (banco `tarsys_backoffice`) e um servidor de e-mail de teste com caixa de entrada no navegador, e um quickstart que leva do clone à API rodando. Credenciais de desenvolvimento ficam fora do repositório (User Secrets ou `.env` ignorado pelo git). **[Lucas, 26/11]** Imagem do servidor de e-mail: **[Builder]**.

**Documentação**

- **FR-028**: Os padrões de código e de processo do CRM (`docs/padroes/`, `docs/processo/quality-gates.md`, `docs/processo/orquestracao-agentes.md`) **não são copiados**: o Backoffice aponta para os do `crm-server` e mantém só `docs/padroes/README.md` e `docs/processo/README.md` com o que é diferente aqui (ex.: checklist de segurança nos PRs do módulo Identidade, controllers `/connect/*` do OpenIddict). **[Lucas, 26/11]** Esses dois arquivos são atualizados nesta feature com o que a fundação decidir (estrutura por módulo, nomes dos projetos).

### Key Entities

- **Auditoria** (`comum`): quem, `act` (suporte, a partir da 006), quando, entidade, id, ação, antes, depois, `CorrelationId`.
- **OutboxMensagem** (`comum`): id (= `eventId`), tipo, versão, tenant, corpo, criado em, status (`Pendente | Entregue | Falhou`), tentativas, próxima tentativa, último erro.
- **ParametroDefinicao** (`gestao`): chave, tipo, padrão, módulo, escopos permitidos, descrição, validação.
- **ParametroValor** (`gestao`): definição, escopo, id do escopo, valor.

## Backoffice Tarsys — Impacto na plataforma *(mandatory)*

- **Feature do roadmap**: [001 — Fundação](../../docs/produto/roadmap-features.md)
- **Módulo(s) afetado(s)**: Comum (auditoria, outbox), Gestao (parâmetros), Identidade (só o contexto de banco vazio e a fronteira). Nada cruza a fronteira entre módulos.
- **Quem usa**: equipe de desenvolvimento e agentes (features seguintes), staff (saúde do serviço), CRM e Bot (recebem webhooks a partir da 004).
- **Parâmetros novos**: todos os `auth.*` da visão §7.5, com padrão, mínimo e máximo de lá, escopos `Sistema | Empresa`, alterados só pelo staff:

  | Chave | Tipo | Padrão (preserva comportamento) | Mín–máx | Escopos | Quem altera |
  |---|---|---|---|---|---|
  | `auth.tokenAcesso.minutos` | int | 10 | 5–15 | Sistema, Empresa | Staff |
  | `auth.sessao.colaborador.maximoHoras` | int | 12 | 1–16 | Sistema, Empresa | Staff |
  | `auth.sessao.colaborador.ociosoMinutos` | int | 120 | 5–240 | Sistema, Empresa | Staff |
  | `auth.sessao.privilegiada.maximoHoras` | int | 12 | 1–12 | Sistema, Empresa | Staff |
  | `auth.sessao.privilegiada.ociosoMinutos` | int | 30 | 5–60 | Sistema, Empresa | Staff |
  | `auth.codigoEmail.validadeMinutos` | int | 10 | 5–15 | Sistema, Empresa | Staff |
  | `auth.bloqueio.tentativas` | int | 5 | 3–10 | Sistema, Empresa | Staff |
  | `auth.bloqueio.minutos` | int | 15 | 5–60 | Sistema, Empresa | Staff |
  | `auth.senhaProvisoria.validadeHoras` | int | 72 | 1–168 | Sistema, Empresa | Staff |
  | `auth.convite.validadeHoras` | int | 72 | 1–168 | Sistema, Empresa | Staff |
  | `auth.senha.tamanhoMinimo` | int | 8 | 8–64 | Sistema, Empresa | Staff |
  | `auth.suporte.duracaoMinutos` | int | 60 | 15–240 | Sistema, Empresa | Staff |

- **Contratos com os produtos**: nenhum contrato novo. O transporte de webhook segue o do CRM; os eventos de verdade entram na 004. Avisar CRM e Bot: não.
- **Impacto em outras empresas**: nenhum; ainda não há empresa cadastrada. Os parâmetros só mudam o comportamento quando a 003 passar a lê-los, e com os padrões já decididos.
- **Serve para todos os clientes e produtos?** Sim: é infraestrutura comum, sem nada por cliente (Art. I).
- **Segurança e LGPD**: nenhum dado pessoal novo. Sensíveis desta feature: segredo HMAC dos destinos e senha do SMTP, só em secret de ambiente; corpo de e-mail fora do log; auditoria com exclusão de campos sensíveis, já pronta para a 003 (Art. XI).

## Fluxos para o front *(mandatory)*

Nenhum fluxo novo: a 001 não tem endpoint usado por front (só `/health`, `/health/ready` e o OpenAPI de desenvolvimento). Ela fecha dois pontos comuns de [`docs/front/00-referencia-comum.md`](../../docs/front/00-referencia-comum.md), que é atualizado nesta feature:

| Fluxo | Arquivo em `docs/front/` | Novo ou alterado | O que muda para o front |
|---|---|---|---|
| Referência comum | `00-referencia-comum.md` | alterado | Formato final do ProblemDetails (seção 5) e endereço de desenvolvimento (seção 1) |

- **Detalhes ainda abertos para o front**: porta de desenvolvimento (seção 1).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um command de exemplo enviado pela API é gravado, auditado e gera um evento que chega assinado e válido a um receptor no formato do CRM em menos de 10 segundos, num teste automatizado.
- **SC-002**: Com o receptor fora do ar, nenhum evento é perdido: depois que ele volta, 100% dos eventos pendentes são entregues na rodada seguinte.
- **SC-003**: Um parâmetro `auth.*` é lido com o padrão do Sistema para uma empresa sem valor e com o valor próprio para uma empresa com sobrescrita, e um valor fora da faixa é recusado, tudo em teste automatizado.
- **SC-004**: Quem implementa a feature 002 cria um caso de uso novo (command, validação, handler, controller, teste) sem escrever código de transação, auditoria ou mapeamento de erro.
- **SC-005**: A CI roda em cada PR e bloqueia warning, teste quebrado, violação de fronteira entre módulos e pacote vulnerável.
- **SC-006**: Nenhum log produzido pelos testes contém segredo HMAC, senha do SMTP ou corpo de e-mail (verificado por teste).

## Assumptions

- .NET na versão LTS vigente (.NET 10) e PostgreSQL, como no CRM.
- Pacotes já previstos na stack da constituição (EF Core + provider Postgres, FluentValidation, Serilog, OpenTelemetry, xUnit, AwesomeAssertions, NSubstitute, Testcontainers) entram com a aprovação registrada no PR, como no CRM (Art. IX). Identity e OpenIddict só entram na 003.
- O servidor SMTP de teste nos testes de integração roda em container. A imagem exata e se ela precisa de pacote novo: **[Builder]**, perguntando antes de adicionar (Art. IX).
- O command e a query de exemplo existem só no projeto de testes e não vão para produção. **[Proposta]**
- Docker Compose **da VPS** e proxy ficam para quando houver deploy (visão §11); esta feature não publica nada. O Compose de **desenvolvimento** entra nesta feature (FR-027a).
- Desenvolvimento e testes exigem Docker na máquina (Testcontainers e Compose de desenvolvimento).
- O repositório remoto é `Tarsys-Tecnologia/backoffice-server` no GitHub.

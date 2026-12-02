# Feature Specification: Login único

**Feature Branch**: `003-login-unico`

**Created**: 2026-12-02

**Status**: Aprovada no G1 em 2026-12-02 (Lucas)

**Input**: User description: "Feature 003 do roadmap (docs/produto/roadmap-features.md): login único da Tarsys. Pessoa e Acesso com cargo, unidades e produtos liberados; API de autenticação do front de login (entrar, código do e-mail, trocar senha, esqueci e redefinir, ativar convite, sair, sessão); 2FA por e-mail; convite e senha provisória; OIDC (discovery, JWKS, authorize em passthrough para o front de login, token, logout, revoke; clientes crm-web, bot-web, backoffice-web, conta-web; client credentials crm-api e bot-api); claims da visão §7.4; sessões com ocioso e máximo por cargo, refresh rotativo, sair de todos os produtos; segurança da tela (mensagem única, bloqueio, limite por IP, registro de autenticação, CORS do token); staff entrando no Backoffice no lugar da chave provisória da 002; 'definir administrador da empresa' no cadastro do staff [Lucas, 01/12]; chaves de assinatura e Data Protection persistidas. Pendências da 001/002: token de convite fora da URL, rate limiting, ForwardedHeaders/AllowedHosts, chaves do Data Protection persistidas e cifradas. Fecha os fluxos do front 00–09."

Legenda: **[Lucas]** = decidido pelo Lucas. **[Proposta]** = decisão do Claude, aceita até ser contestada. **[Builder]** = a critério de quem implementa.

## Contexto

É a entrega principal de dezembro: um login só para todos os produtos da Tarsys (CRM, TarsysBot e o próprio Backoffice), em `login.tarsys.com.br`. A pessoa digita **código da empresa + usuário + senha**, passa pelo código do e-mail quando o cargo exige, e cada produto recebe um token que valida sozinho (visão §7, ADR-0002 a ADR-0005). Base: a 001 (pipeline, auditoria, outbox, e-mail, parâmetros `auth.*`) e a 002 (empresas, unidades, produtos, licenças). Os fluxos do front já estão desenhados em `docs/front/00` a `09`; esta spec fecha os detalhes que estão marcados **[Spec 003]** neles.

Quem usa: as pessoas das empresas clientes (pelo front de login e pelos produtos), o staff da Tarsys (no painel interno, agora com login de verdade) e os serviços do CRM e do Bot (credencial própria para ler a configuração no Backoffice, consumida na 004).

## Clarifications

### Session 2026-12-02

- Q: Na 003, o staff cria só o administrador da empresa ou também os outros acessos? → A: Também os outros: o staff cria e mantém acessos de qualquer cargo (criar, desativar, reativar, senha provisória, reenviar convite) sob `/api/v1/empresas/{empresaId}/acessos`; a 005 é só a versão do cliente, com as regras de gerente. [Lucas] (US4, FR-031a)
- Q: Como nasce o primeiro acesso do staff? → A: Por um comando de linha rodado uma vez por ambiente ("criar staff" com nome, usuário e e-mail), que cria o acesso `StaffTarsys` e manda o convite; recusa se já houver staff ativo. Nada de dado de acesso no código ou na configuração. [Lucas] (FR-031)
- Q: O que acontece com a chave provisória do staff (`X-Chave-Staff`) com o login? → A: Continua aceita em Development, Testes e Staging até a spec 005, ao lado do token, com aviso no log a cada uso; nunca em Production. A 005 remove a chave. [Lucas] (FR-029)
- Q: Na homologação, como o front de login fala com a API sem perder o cookie da sessão (front no localhost, API no Render)? → A: Só em Staging, a API aceita o front de login de outra origem: cookie de sessão com `SameSite=None; Secure` e CORS com credenciais para as origens configuradas da API de autenticação. Em Production fica `SameSite=Lax`, mesmo host e sem CORS na API de autenticação. [Lucas] (FR-011, FR-011a)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Colaborador entra no CRM pelo login único (Priority: P1)

Um colaborador abre o CRM, é levado à tela de login da Tarsys, digita código da empresa, usuário e senha, e volta ao CRM já logado. O CRM recebe um token que valida sozinho, sem chamar o Backoffice. Se a mesma pessoa abrir o Bot em seguida, entra sem digitar a senha de novo, desde que tenha o Bot liberado.

**Why this priority**: é o "Pronto quando" da feature e o que o piloto precisa no primeiro dia.

**Independent Test**: com uma empresa, uma unidade, licença `Trial` no CRM e um colaborador ativo com o CRM liberado, fazer o fluxo completo (authorize → entrar → token) e validar o token só com a chave pública publicada.

**Acceptance Scenarios**:

1. **Given** um colaborador ativo com o CRM liberado e licença do CRM não cancelada, **When** ele entra com código da empresa (em qualquer caixa), usuário e senha corretos, **Then** o CRM recebe um token de acesso com o produto `CRM`, a empresa, o acesso, o cargo `Colaborador` e as unidades dele, válido pela chave pública.
2. **Given** a mesma pessoa já logada, **When** abre o Bot (liberado para ela), **Then** recebe o token do Bot sem digitar a senha.
3. **Given** um acesso sem o Bot liberado, ou com a licença do Bot `Cancelada`, **When** abre o Bot, **Then** o Bot recebe a recusa `access_denied` e mostra a mensagem; licença `Suspensa` ou vencida **deixa entrar** (o produto aplica somente leitura).
4. **Given** um acesso desativado, empresa inexistente, usuário inexistente ou senha errada, **When** tenta entrar, **Then** recebe sempre `CREDENCIAIS_INVALIDAS`, com o mesmo tempo de resposta.
5. **Given** um token emitido, **When** o produto o renova antes do fim da sessão, **Then** recebe um novo par de tokens e o refresh antigo deixa de valer; reusar o antigo derruba toda a sessão daquela renovação.

---

### User Story 2 - Cargo privilegiado passa pelo código do e-mail (Priority: P1)

Administrador, Gerente e staff sempre recebem um código de 6 dígitos no e-mail depois da senha, a cada login novo. O colaborador que tiver e-mail e o 2FA ligado também.

**Why this priority**: é regra de segurança dos cargos que mexem em acessos e configuração [Lucas]; faz parte do "Pronto quando".

**Independent Test**: login de um Administrador até a etapa do código, ler o código no e-mail de teste, concluir e receber o token com a indicação de que passou pelo segundo fator.

**Acceptance Scenarios**:

1. **Given** um Administrador, **When** acerta a senha, **Then** a resposta pede a etapa `CodigoEmail`, o código vai para o e-mail dele e nenhum token é emitido antes do código.
2. **Given** a etapa do código, **When** ele digita o código certo dentro de 10 minutos, **Then** o login conclui e o token registra senha + código.
3. **Given** código errado 5 vezes ou vencido, **When** ele tenta de novo, **Then** recebe `CODIGO_INVALIDO` e precisa recomeçar o login.
4. **Given** um pedido de reenvio antes de 60 segundos, **When** pede, **Then** recebe `MUITAS_TENTATIVAS` com o tempo de espera.

---

### User Story 3 - Primeiro acesso: convite ou senha provisória (Priority: P1)

Quem tem e-mail recebe um convite com link de uso único (72 h) e define a senha nele, confirmando o e-mail ao mesmo tempo. O colaborador sem e-mail recebe uma senha provisória (mostrada uma vez, 72 h) e é obrigado a trocá-la no primeiro login.

**Why this priority**: sem isso nenhum acesso novo consegue entrar.

**Independent Test**: criar um acesso com e-mail, abrir o link do e-mail de teste, definir a senha e entrar; criar um colaborador sem e-mail com senha provisória, entrar e ser obrigado a trocar.

**Acceptance Scenarios**:

1. **Given** um convite válido, **When** a pessoa define uma senha que cumpre a política, **Then** o acesso fica `Ativo`, o e-mail fica confirmado e o link deixa de valer.
2. **Given** um convite vencido ou já usado, **When** a pessoa abre o link, **Then** recebe `LINK_INVALIDO`.
3. **Given** um colaborador com senha provisória, **When** entra com ela, **Then** a resposta pede a etapa `TrocarSenha` e nenhum token é emitido até a troca.
4. **Given** a senha provisória vencida, **When** tenta entrar, **Then** recebe `CREDENCIAIS_INVALIDAS`.
5. **Given** o link do convite, **Then** o token do convite nunca aparece no caminho da URL das chamadas à API (vai no corpo), para não cair em log.

---

### User Story 4 - Staff define o administrador da empresa e entra no Backoffice (Priority: P1)

O staff, já logado no painel interno com o próprio acesso (empresa `TARSYS`, 2FA obrigatório), define o administrador de uma empresa cliente: o sistema cria o acesso `Administrador` com todas as unidades e manda o convite. O login substitui a chave provisória `X-Chave-Staff` da 002.

**Why this priority**: sem administrador nenhuma empresa cliente entra; sem o login do staff a API do staff não pode ir para produção (SC-003 da 002).

**Independent Test**: staff entra pelo front de login no cliente `backoffice-web`, recebe o token do Backoffice e chama a API do staff com ele; define o administrador de uma empresa e o convite chega ao e-mail.

**Acceptance Scenarios**:

1. **Given** um acesso `StaffTarsys` ativo, **When** entra no cliente do painel interno, **Then** recebe token do Backoffice com cargo `StaffTarsys` e passa pelo código do e-mail.
2. **Given** a API do staff, **When** chamada com esse token, **Then** atende; com token de outro cargo, de outro produto ou sem token, **Then** recusa (403 ou 401).
3. **Given** uma empresa sem administrador, **When** o staff define nome, usuário e e-mail do administrador, **Then** nasce o acesso `Administrador` `Pendente` com todas as unidades e os produtos com licença não cancelada, e o convite é enviado.
4. **Given** o usuário já usado na empresa, **When** o staff tenta, **Then** recebe `USUARIO_DUPLICADO`.
5. **Given** uma empresa cliente, **When** o staff cria um colaborador sem e-mail com as unidades e o CRM liberado e gera a senha provisória, **Then** o colaborador entra pelo front de login e é obrigado a trocar a senha. [Lucas]
6. **Given** um acesso ativo, **When** o staff o desativa, **Then** as sessões dele caem e o próximo login recebe `CREDENCIAIS_INVALIDAS`; reativado, volta a entrar.

---

### User Story 5 - Sessão com tempo ocioso, máximo por cargo e saída de todos os produtos (Priority: P1)

A sessão cai se a pessoa ficar parada além do tempo ocioso do cargo, e cai de qualquer jeito no máximo do cargo (o turno). Sair num produto encerra a sessão de login e todos os produtos abertos nela. Trocar ou redefinir a senha também encerra as sessões daquele acesso.

**Why this priority**: regra de segurança e de operação definida pelo Lucas (visão §7.5); faz parte do "Pronto quando".

**Independent Test**: com o parâmetro de ocioso reduzido no teste, tentar renovar depois do tempo e ser recusado; sair num produto e ver a renovação do outro produto recusada.

**Acceptance Scenarios**:

1. **Given** um colaborador logado, **When** passa do tempo ocioso do cargo sem renovar, **Then** a renovação é recusada e ele precisa entrar de novo.
2. **Given** uma sessão ativa e renovada sem parar, **When** chega ao máximo do cargo, **Then** a renovação é recusada.
3. **Given** a pessoa logada no CRM e no Bot, **When** sai pelo CRM, **Then** a sessão de login acaba e a renovação do Bot é recusada.
4. **Given** um acesso que troca ou redefine a senha, **When** a operação conclui, **Then** as outras sessões e renovações daquele acesso deixam de valer.
5. **Given** o staff alterando um parâmetro de sessão de uma empresa, **When** os acessos dela entram de novo, **Then** valem os novos tempos.

---

### User Story 6 - Esqueci a senha (Priority: P2)

Quem tem e-mail confirmado pede a redefinição com código da empresa + usuário e recebe um link de uso único (1 h). A resposta é sempre a mesma, exista ou não o acesso.

**Why this priority**: necessário no piloto, mas o colaborador sem e-mail resolve com o gerente (senha provisória).

**Independent Test**: pedir redefinição para um acesso com e-mail, usar o link e entrar com a senha nova; pedir para um acesso inexistente e receber a mesma resposta.

**Acceptance Scenarios**:

1. **Given** um acesso com e-mail confirmado, **When** pede a redefinição, **Then** recebe 202 e o link chega por e-mail.
2. **Given** acesso inexistente ou sem e-mail, **When** pede, **Then** recebe o mesmo 202 e nenhum e-mail sai.
3. **Given** o link válido, **When** define a nova senha, **Then** a senha muda, o link deixa de valer e todas as sessões do acesso caem.

---

### User Story 7 - Tela de login protegida contra tentativa e erro (Priority: P1)

A tela não diz qual parte estava errada, bloqueia a pessoa por um tempo depois de erros seguidos, limita tentativas por IP e registra tudo o que acontece na autenticação, sem guardar senha nem código.

**Why this priority**: o login é a porta de todos os produtos; Art. XI.

**Independent Test**: errar a senha o número de vezes do parâmetro e ver a pessoa bloqueada com a mesma mensagem; disparar muitas tentativas do mesmo IP e receber 429; conferir o registro de autenticação.

**Acceptance Scenarios**:

1. **Given** 5 erros seguidos (parâmetro), **When** a pessoa tenta de novo, mesmo com a senha certa, **Then** recebe `CREDENCIAIS_INVALIDAS` até passar o tempo de bloqueio; se tem e-mail, recebe um aviso.
2. **Given** muitas tentativas do mesmo IP, **When** passa do limite, **Then** recebe 429 `MUITAS_TENTATIVAS` com `Retry-After`.
3. **Given** qualquer login, código enviado, troca ou redefinição de senha e saída, **Then** fica um registro com data, acesso (se identificado), IP, navegador e correlação, sem senha nem código.

---

### User Story 8 - Serviços do CRM e do Bot com credencial própria (Priority: P2)

O CRM e o Bot (servidores) obtêm um token do Backoffice com a própria credencial para ler a configuração da empresa (a leitura em si é da 004).

**Why this priority**: prepara a 004; não bloqueia o piloto do login.

**Independent Test**: pedir token com a credencial do `crm-api` e receber token do Backoffice com o escopo de configuração; credencial errada é recusada.

**Acceptance Scenarios**:

1. **Given** a credencial do `crm-api`, **When** pede token, **Then** recebe token do Backoffice com o escopo `backoffice.configuracao`.
2. **Given** credencial errada, **When** pede, **Then** é recusada.

---

### Edge Cases

- Código da empresa digitado em minúsculas ou com espaços nas pontas: funciona (normalizado como na 002).
- Empresa `Desativada` (estado da 002, desativação na 004): ninguém dela entra (`CREDENCIAIS_INVALIDAS`).
- Acesso `Pendente` (convite não aceito) tentando entrar: `CREDENCIAIS_INVALIDAS`.
- Pessoa bloqueada que pede redefinição de senha: o link chega; redefinir desbloqueia (teste na fase 9).
- Dois convites para o mesmo acesso (reenvio): só o último vale.
- Mesmo e-mail em duas pessoas: tudo parte do acesso (código + usuário), nunca de busca por e-mail.
- Renovação com refresh já usado (roubo ou corrida de abas): a família inteira é revogada; o front volta para o login.
- Cliente OIDC pedindo um `redirect_uri` não cadastrado: recusa sem redirecionar.
- Homologação com navegador que bloqueia cookie de terceiros: o login não conclui (o cookie não volta); o front passa a usar o proxy do servidor de desenvolvimento (FR-011a).
- Front de outra origem chamando o token ou a API de autenticação: CORS recusa, salvo as origens configuradas (token: origens dos clientes; API de autenticação: só em Staging, FR-011a).
- Licença do produto vencida (data passou) mas não cancelada: entra (somente leitura é do produto).
- Staff tentando entrar no CRM ou no Bot direto: `access_denied` (o staff só tem o Backoffice; suporte é da 006).
- Relógio: tokens comparados em segundos inteiros (contrato `token.md`).
- Chaves de assinatura ou do Data Protection trocadas por um deploy: sessões e tokens válidos continuam valendo (chaves persistidas, publicação da chave nova antes de usá-la).

## Requirements *(mandatory)*

### Functional Requirements

**Pessoa e acesso**

- **FR-001**: O sistema MUST separar Pessoa (nome, e-mail opcional, senha, 2FA, bloqueio) de Acesso (empresa, usuário único na empresa, situação `Pendente | Ativo | Desativado`, um cargo, unidades e produtos liberados). Uma pessoa tem um acesso no MVP. (visão §7.1)
- **FR-002**: E-mail não é único entre pessoas; convite, redefinição e código partem sempre do acesso. (visão §7.1)
- **FR-003**: Cargos fixos: `StaffTarsys` (só na empresa `TARSYS`, só o produto `BACKOFFICE`), `Administrador` (todas as unidades), `Gerente`, `Colaborador`. E-mail e 2FA obrigatórios para os três primeiros; opcionais para o Colaborador. (visão §7.2)
- **FR-004**: Usuário: 3 a 30 caracteres, minúsculas, dígitos, `.`, `-`, `_`; único na empresa (`USUARIO_DUPLICADO`).
- **FR-005**: Política de senha: mínimo do parâmetro `auth.senha.tamanhoMinimo` (8), sem exigir símbolos, recusando as senhas mais comuns e a senha igual ao usuário. (visão §7.3)

**Login e etapas**

- **FR-006**: `entrar` recebe código da empresa, usuário e senha e responde a etapa seguinte: `Concluido`, `CodigoEmail` ou `TrocarSenha`, gravando a sessão de login (parcial enquanto faltar etapa). (visão §7.3, `docs/front/02`)
- **FR-007**: Qualquer recusa no `entrar` (empresa, usuário, senha, acesso desativado ou pendente, pessoa bloqueada, empresa desativada) MUST responder `CREDENCIAIS_INVALIDAS` com tempo indistinguível. (visão §7.7)
- **FR-008**: Código do e-mail: 6 dígitos, validade `auth.codigoEmail.validadeMinutos` (10), no máximo 5 tentativas, reenvio após 60 s, pedido a cada login novo, sem "lembrar este computador". Errado ou vencido: `CODIGO_INVALIDO`. (visão §7.3)
- **FR-009**: Trocar senha obrigatória (senha provisória) e troca voluntária exigem a senha atual ou a sessão parcial da etapa `TrocarSenha`; concluída, revogam as outras sessões do acesso.
- **FR-010**: `sessao` informa quem está logado e qual etapa falta, para o front retomar o fluxo. (`docs/front/00`)
- **FR-011**: A API de autenticação do front de login é protegida contra CSRF em todos os ambientes; o cookie de sessão é httpOnly e Secure, com `SameSite=Lax` em Production e Development. (visão §7.7)
- **FR-011a**: Só em Staging (homologação), o front de login pode estar em outra origem: o cookie de sessão usa `SameSite=None; Secure` e a API de autenticação aceita CORS com credenciais apenas das origens configuradas (`Cors:Origens`). CSRF continua exigido. Development e Production não mudam: em Production essa abertura não existe (front e API no mesmo host, sem CORS na API de autenticação), com teste. **Risco aceito:** navegadores que bloqueiam cookies de terceiros (Safari, modo anônimo, futuras versões do Chrome) podem recusar esse cookie; nesse caso a saída é o front de login usar o proxy do servidor de desenvolvimento (mesma origem para o navegador), sem mudança na API. As duas configurações ficam documentadas em `docs/front/00-referencia-comum.md`. [Lucas]

**Convite, senha provisória e redefinição**

- **FR-012**: Convite: link de uso único, validade `auth.convite.validadeHoras` (72); aceitar define a senha, confirma o e-mail e ativa o acesso. Reenviar invalida o anterior. Vencido ou usado: `LINK_INVALIDO`. O token vai **no corpo** das chamadas, nunca no caminho da URL (pendência da 001).
- **FR-013**: Senha provisória: gerada pelo sistema, mostrada uma vez a quem a gerou, validade `auth.senhaProvisoria.validadeHoras` (72), troca obrigatória no primeiro login.
- **FR-014**: Esqueci a senha responde sempre 202; só manda link (uso único, 1 h) se o acesso tem e-mail confirmado. Redefinir revoga todas as sessões do acesso.

**OIDC e tokens**

- **FR-015**: Publicar descoberta OIDC e chaves públicas; emissor `https://login.tarsys.com.br` (configurável por ambiente). (`docs/contratos/token.md`)
- **FR-016**: Clientes públicos com Authorization Code + PKCE: `crm-web` (`aud = CRM`), `bot-web` (`TARSYSBOT`), `backoffice-web` (`BACKOFFICE`, só `StaffTarsys`), `conta-web` (`BACKOFFICE`, escopo `backoffice.acessos`, só Administrador e Gerente). Clientes confidenciais com client credentials: `crm-api` e `bot-api` (escopo `backoffice.configuracao`). Redirecionamentos e origens cadastrados por cliente e por ambiente.
- **FR-017**: Sem sessão de login, o authorize leva ao front de login (rota configurável) e volta depois do login; com sessão, emite o código direto.
- **FR-018**: O authorize recusa com `access_denied` quando o acesso não tem o produto liberado, a licença do produto está `Cancelada`, ou o cargo não pode usar o cliente. Licença `Suspensa` ou vencida deixa entrar. (visão §7.3)
- **FR-019**: Access token JWT assinado e **não criptografado**, validade `auth.tokenAcesso.minutos` (10), com as claims do contrato: `iss`, `aud`, `sub` (= AcessoId), `pessoa_id`, `tenant_id` (= EmpresaId), `name`, `preferred_username`, `cargo`, `unidades` (ids ou `"*"`), `amr` (`pwd` ou `pwd`+`otp`). (visão §7.4, `docs/contratos/token.md`)
- **FR-020**: Refresh token rotativo: cada uso gera um novo; reuso de um já usado revoga a família.
- **FR-021**: `revoke` e `logout` (end session) disponíveis; o logout encerra a sessão de login e revoga as renovações de **todos os produtos** abertos nela.
- **FR-022**: O endpoint de token só aceita chamadas de navegador das origens cadastradas dos clientes (CORS). (visão §7.7)

**Sessões**

- **FR-023**: Tempo ocioso e máximo por cargo, pelos parâmetros `auth.sessao.colaborador.*` e `auth.sessao.privilegiada.*` (Administrador, Gerente e Staff), com sobrescrita por empresa feita só pelo staff. Ocioso = tempo sem renovar; máximo conta do início da sessão. (visão §7.5)
- **FR-024**: Trocar ou redefinir a senha e desativar o acesso revogam as sessões e renovações daquele acesso. (O evento `AcessoRevogado` para os produtos é da 004.)

**Segurança da tela**

- **FR-025**: Bloqueio da pessoa após `auth.bloqueio.tentativas` (5) erros seguidos, por `auth.bloqueio.minutos` (15); aviso por e-mail se tiver. (visão §7.7)
- **FR-026**: Limite por IP nos endpoints de autenticação e de token, com 429 `MUITAS_TENTATIVAS` e `Retry-After`; limites exatos **[Builder]**, registrados no plano.
- **FR-027**: Registro de autenticação para login (sucesso e falha com motivo interno), código enviado, troca e redefinição de senha, convite aceito, revogação e saída: data, acesso (se identificado), IP, navegador, correlação; nunca senha, código ou token. Retenção mínima de 6 meses (como a 001).
- **FR-028**: Atrás do proxy, o IP e o esquema vêm dos cabeçalhos encaminhados só de proxies confiáveis, e os hosts aceitos são restritos por ambiente (pendência da 001).

**Staff**

- **FR-029**: A API do staff aceita o token do Backoffice com cargo `StaffTarsys` (cliente `backoffice-web`). A chave provisória `X-Chave-Staff` da 002 continua aceita só em Development, Testes e Staging até a spec 005, ao lado do token, com aviso no log a cada uso (sem a chave); em Production, só o token. A 005 remove a chave. [Lucas]
- **FR-030**: O staff define o administrador de uma empresa (nome, usuário, e-mail): cria o acesso `Administrador` `Pendente`, com todas as unidades e os produtos de licença não cancelada, e envia o convite. Auditado. [Lucas, 01/12]
- **FR-031a**: O staff cria e mantém acessos de qualquer cargo de uma empresa (`/api/v1/empresas/{empresaId}/acessos`): criar (nome, usuário, e-mail, cargo, unidades, produtos liberados), alterar cargo, unidades e produtos, desativar, reativar, gerar senha provisória e reenviar convite. Regras: e-mail obrigatório para Administrador e Gerente; unidades da própria empresa; produtos só os de licença não cancelada (e nunca `BACKOFFICE` para cliente); não desativar nem rebaixar o último Administrador ativo. Toda alteração de cargo, unidades, produtos ou desativação revoga as sessões do acesso. A versão do cliente, com as regras de gerente, é da 005. [Lucas]
- **FR-031**: O primeiro acesso `StaffTarsys` (empresa `TARSYS`) nasce por um comando de linha rodado uma vez por ambiente, com nome, usuário e e-mail: cria o acesso `Pendente` com o produto `BACKOFFICE` e envia o convite. Recusa se já existir algum staff ativo. Nenhum dado de acesso fica no código ou na configuração. Os demais staff são criados pela API do staff (FR-031a), já com login. [Lucas]

**Chaves**

- **FR-032**: Chaves de assinatura dos tokens e chaves do Data Protection persistidas fora da imagem e protegidas, sobrevivendo a restart e deploy; a chave nova de assinatura aparece nas chaves públicas antes de ser usada. (visão §11, pendência da 001)

**Auditoria e erros**

- **FR-033**: Criação e alteração de pessoa e acesso entram na auditoria da 001 sem senha, hash, código ou token.
- **FR-034**: Erros novos no catálogo (`docs/contratos/erros.md`): `CREDENCIAIS_INVALIDAS` 401, `CODIGO_INVALIDO` 401, `MUITAS_TENTATIVAS` 429, `LINK_INVALIDO` 410, `USUARIO_DUPLICADO` 409. (visão §9.3)

### Key Entities

- **Pessoa**: identidade única: nome, e-mail (opcional), e-mail confirmado, hash da senha, 2FA ligado, bloqueio, troca de senha obrigatória.
- **Acesso**: pessoa + empresa: usuário, situação, cargo, unidades (ids da Gestao), produtos liberados; é o `sub` do token.
- **Código de verificação**: código do e-mail de uma tentativa de login: validade, tentativas.
- **Token de uso único**: convite ou redefinição: finalidade, validade, usado em.
- **Sessão de login**: a sessão em `login.tarsys.com.br`: acesso, início, última atividade, etapa pendente; liga as autorizações dos produtos abertos nela.
- **Registro de autenticação**: o que aconteceu na autenticação, para investigação.
- **Clientes OIDC**: os quatro fronts e os dois serviços, com redirecionamentos, origens e escopos.

## Backoffice Tarsys — Impacto na plataforma *(mandatory)*

- **Feature do roadmap**: [003 — Login único](../../docs/produto/roadmap-features.md)
- **Módulo(s) afetado(s)**: Identidade (novo de verdade: pessoa, acesso, sessões, OIDC). Gestao só é lida (empresa, unidades, licenças) por uma consulta interna, sem FK entre schemas (ADR-0001).
- **Quem usa**: pessoas das empresas clientes (front de login e produtos), staff Tarsys (painel interno), serviços do CRM e do Bot.
- **Parâmetros novos**: nenhum; usa os `auth.*` da 001.
- **Contratos com os produtos** (`docs/contratos/`): `token.md` fechado (claims, clientes, escopos, `amr`); `erros.md` com os códigos da §9.3. Avisar CRM e Bot: **sim** (formato final do token, clientes e escopos, regra de renovar só com atividade). Eventos (`AcessoRevogado`) ficam para a 004.
- **Impacto em outras empresas**: nenhum dado cruza empresas; o token carrega só a empresa do acesso.
- **Serve para todos os clientes e produtos?** Sim (Art. I).
- **Segurança e LGPD**: senha só como hash; código e tokens de uso único só como hash; nada disso em log nem na auditoria; registro de autenticação com IP e navegador (dado pessoal, retenção da 001); e-mail e nome da pessoa auditados normalmente.

## Fluxos para o front *(mandatory)*

Front de login (`login.tarsys.com.br`), painel interno do staff e fronts dos produtos. Os arquivos já existem como desenho; esta spec fecha os pontos **[Spec 003]**:

| Fluxo | Arquivo em `docs/front/` | Novo ou alterado | O que muda para o front |
|---|---|---|---|
| Referência comum | `00-referencia-comum.md` | alterado | Endereços, cookie (`SameSite=None` só na homologação), CSRF, CORS, limites, erros novos; `Authorization: Bearer` do staff; `X-Chave-Staff` só fora de produção até a 005 |
| Entrar num produto (OIDC + PKCE) | `01-entrar-num-produto-oidc.md` | alterado | Clientes, escopos, redirecionamentos, `access_denied` |
| Login com código da empresa | `02-login-codigo-empresa-usuario-senha.md` | alterado | Etapas, erros, bloqueio |
| Código por e-mail | `03-codigo-por-email-2fa.md` | alterado | Tentativas, reenvio, validade |
| Primeiro acesso por convite | `04-primeiro-acesso-por-convite.md` | alterado | Token do convite no corpo (não na URL) |
| Senha provisória | `05-senha-provisoria-e-troca-obrigatoria.md` | alterado | Etapa `TrocarSenha` |
| Esqueci a senha | `06-esqueci-a-senha-e-redefinicao.md` | alterado | Sempre 202; link de 1 h |
| Renovação e sessão | `07-renovacao-do-token-e-sessao.md` | alterado | Ocioso e máximo por cargo; refresh rotativo |
| Sair | `08-sair.md` | alterado | Sai de todos os produtos |
| Staff: login e administrador da empresa | `10-staff-empresas.md` | alterado | Token no lugar da chave; definir administrador |
| Staff: acessos das empresas | `13-staff-acessos.md` | novo | Criar, alterar, desativar, reativar, senha provisória, reenviar convite |

- **Detalhes ainda abertos para o front**: os da área "Minha empresa" (`09`) ficam para a 005.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um colaborador do piloto entra pelo front de login com código da empresa + usuário + senha e o token recebido é aceito por um validador que só conhece a chave pública publicada (teste automatizado de ponta a ponta).
- **SC-002**: Um Administrador só recebe token depois do código do e-mail, e o token indica senha + código.
- **SC-003**: Um acesso desativado, a empresa inexistente, o usuário inexistente e a senha errada recebem a mesma resposta, e a diferença de tempo entre eles não permite distinguir os casos (medida em teste).
- **SC-004**: Com o tempo ocioso do parâmetro esgotado, a renovação é recusada; com o máximo do cargo esgotado, também (teste com relógio controlado).
- **SC-005**: Sair por um produto impede a renovação em todos os produtos daquela sessão.
- **SC-006**: Nenhuma senha, código, token de uso único ou token de acesso aparece em log, auditoria ou registro de autenticação (teste automatizado).
- **SC-007**: Em Production, a API do staff só atende com o token do staff.
- **SC-008**: Restart ou novo deploy não derruba sessões nem invalida tokens ainda válidos.
- **SC-009**: Os fluxos `00` a `08`, `10` e `13` em `docs/front/` permitem ao front montar as telas sem consultar o código.

## Assumptions

- Base da 001 e da 002 implementada (pipeline, auditoria, outbox, e-mail, parâmetros `auth.*`, empresas, unidades, licenças).
- O front de login é outro projeto (do sócio), servido no mesmo host `login.tarsys.com.br` em produção; a API de autenticação não precisa de CORS lá. Na homologação o front fica em outra origem (FR-011a).
- Desativar a empresa e o evento `AcessoRevogado` são da 004; modo suporte (`act`) é da 006; gestão de acessos pelo cliente (área "Minha empresa") é da 005.
- Credenciais de integração por empresa e produto (ex.: `bot.integracao`) ficam para depois; só `crm-api` e `bot-api` entram aqui.
- Até o front do painel implementar o login, o staff opera na homologação com a chave provisória (FR-029), que sai na 005.
- Pacotes novos (servidor OIDC, identidade, lista de senhas comuns) serão listados no plano para aprovação do Lucas (Art. IX).

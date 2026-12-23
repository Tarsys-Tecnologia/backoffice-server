# Backoffice Tarsys — Visão e Arquitetura (login único e gestão)

**Data:** 2026-11-26
**Autor:** Lucas (Tarsys) com Claude
**Status:** pronto para aprovação do Lucas (revisado por um leitor independente em 26/11). Depois de aprovado, o detalhamento por feature fica em `specs/NNN-*` (Spec Kit), e as regras que valem para todo o projeto vão para a constituição (`.specify/memory/constitution.md`).
**Fontes:** pacote de entrada do Backoffice (25/11), decisões do login único (Lucas + sócio, 25/11), brainstorming de 26/11, spec do Tarsys CRM (`crm-server/docs/produto/visao-e-arquitetura.md`, 22/11), ADRs 0003 a 0010 do CRM, contratos do CRM (`docs/contratos/`) e constituição e roadmap do TarsysBot.

Legenda: **[Lucas]** = decidido pelo Lucas (com o sócio, quando indicado). **[Proposta]** = decisão do Claude, aceita por padrão até ser contestada. **[Builder]** = deixado para quem implementa.

---

## 1. Intenção e porquê

A Tarsys tem três APIs: **Backoffice** (interno), **Tarsys CRM** e **TarsysBot**. Cada uma tem seu banco, e nenhuma lê o banco da outra. **[Lucas]**

O Backoffice é a fonte da verdade de duas coisas que os produtos não podem resolver sozinhos:

1. **Quem é quem (login único).** Uma pessoa entra uma vez, com **código da empresa + usuário + senha**, e usa o CRM e o Bot com o mesmo acesso. Os produtos não guardam senha. **[Lucas]**
2. **O que cada empresa contratou.** Empresas, unidades (lojas), produtos, licenças, módulos, limites e parâmetros. Os produtos leem essa configuração e obedecem. **[Lucas]**

Por que agora: o piloto (um depósito de gás com várias lojas e um único dono) recebe o pós-venda (CRM + Bot) em **janeiro/2027**. O **login do Backoffice é a primeira entrega de dezembro/2026**, e o CRM e o Bot só usam login real depois dele. **[Lucas, 25/11]** Sem o Backoffice, cada produto inventaria o próprio login e o próprio cadastro de empresa, e juntar isso depois custaria mais do que fazer certo agora.

O código antigo do Backoffice (`BackOffice/Antigo`) **não é base** [Lucas]: serve só como referência do que já foi pensado (entidades Customer, Product, Plan, License, StaffUser; produto autenticando por `X-Api-Key`; tenant nascendo no produto).

**O que conta como sucesso:**
- Em dezembro, um colaborador do piloto consegue entrar pelo `login.tarsys.com.br` e cair logado no CRM (ou no Bot), e o produto confia no token sem chamar o Backoffice a cada requisição.
- O administrador desativa alguém e essa pessoa perde o acesso **na hora**, em todos os produtos.
- O segundo cliente (ar-condicionado) entra só com cadastro e configuração, sem código novo.
- O CRM e o Bot trocam o "modo local" pelo Backoffice só por configuração (ADR-0003 do CRM).

## 2. Objetivos, não-objetivos e anti-objetivos

### Objetivos
1. Login único para todos os produtos Tarsys, com ASP.NET Core Identity + OpenIddict. **[Lucas]**
2. Formato único de login: código da empresa + usuário + senha. O e-mail não é identificador de login. **[Lucas]**
3. 2FA por código no e-mail, obrigatório para Administrador, Gerente e Staff Tarsys. **[Lucas]**
4. Cadastro de empresas, unidades, acessos e produtos contratados, feito pela Tarsys no MVP. **[Lucas]**
5. Configuração da empresa por produto (licença, módulos, limites, parâmetros, unidades) servida aos produtos com cache e evento de alteração. **[Proposta, já combinada com CRM e Bot]**
6. Tempos de sessão e regras de segurança configuráveis sem mexer no código. **[Lucas, 26/11]**

### Não-objetivos (agora)
- **Qualquer tela.** Este projeto é só backend. A tela de login, as de primeiro acesso e a tela interna simples de cadastro ficam em outro projeto (front). **[Lucas, 26/11]**
- Login com Google ou qualquer login social. **[Lucas]**
- Uma pessoa em várias empresas. O modelo já separa pessoa de acesso para permitir isso depois, mas o MVP aceita **um acesso por pessoa**. **[Lucas + Proposta]**
- Cadastro self-service (o cliente se cadastra, contrata e ativa sozinho). Previsto no desenho, fora do MVP. **[Lucas]**
- Cargos configuráveis pelo cliente. Os cargos são fixos (seção 7.2). **[Proposta, aceita em 26/11]**
- Aplicativo autenticador (TOTP). Fica como evolução, recomendada primeiro para o staff. **[Proposta]**
- Cobrança, gateway de pagamento e emissão de nota. Entram depois do login (seção 13). **[Proposta, aceita em 26/11]**

### Anti-objetivos (seria fracasso mesmo funcionando)
- Uma pessoa de uma empresa enxergar ou alterar dados de outra empresa, em qualquer produto.
- Staff Tarsys atuar numa empresa sem motivo registrado, sem auditoria ou sem o cliente poder ver.
- Pessoa desativada continuar usando um produto por mais tempo que a janela definida (seção 7.5).
- Mensagem de erro do login que revele se a empresa ou o usuário existe.
- Produto que precise chamar o Backoffice a cada requisição para saber quem está logado.
- Regra por cliente no código (`if (empresa == X)`), como no CRM e no Bot.

## 3. Restrições

- Padrão técnico do CRM **[Lucas]**: .NET / C#, **Controllers + CQRS, sem Minimal APIs**, organização por feature, dispatcher do CRM (ADR-0005 do CRM), pipeline log → módulo → validação → transação, Result Pattern, FluentValidation, EF Core + PostgreSQL, Serilog + OpenTelemetry, xUnit + AwesomeAssertions (no lugar do FluentAssertions, licença paga desde a v8 [Lucas, 26/11]) + NSubstitute + Testcontainers, ProblemDetails com `code` estável, `/api/v1`, nomes de domínio em português, TDD e quality gates.
- Login: **ASP.NET Core Identity + OpenIddict**, dentro do Backoffice, como módulo independente de um monólito modular. **[Lucas]**
- Perguntar antes de adicionar pacote NuGet fora do padrão. Identity e OpenIddict já estão decididos. **[Lucas]**
- Hospedagem barata: VPS + Docker Compose. Nada que exija serviço pago sem decisão do Lucas. **[Lucas]**
- Domínio: **`tarsys.com.br`**, que o Lucas vai registrar. **[Lucas, 26/11]** Até lá, o desenvolvimento usa `localhost`.
- A Tarsys terá CNPJ até dezembro/2026. Hoje o único e-mail é um Gmail. **[Lucas]**
- LGPD: dado pessoal mínimo (nome, usuário, e-mail opcional para colaborador) e registro de todo login e troca de senha.

## 4. Abordagens consideradas

### 4.1 Serviço de login
| Opção | Prós | Contras |
|---|---|---|
| **Serviço próprio em .NET (Identity + OpenIddict)** ✅ | Mesmo stack, sem custo por usuário, controle total do formato de login (código da empresa) | A Tarsys mantém o código de segurança |
| Keycloak / provedor pronto | Recursos prontos | Mais um serviço para operar; formato "código da empresa" exige customização |
| Serviço pago (Auth0, Entra) | Nada para manter | Custo por usuário ativo |

**Escolhida: serviço próprio, dentro do Backoffice como módulo independente. [Lucas + sócio, 25/11]** O documento completo das opções A a D está no artifact "Login único Tarsys: opções".

### 4.2 Como a tela de login se encaixa (o projeto é só backend)
| Opção | Prós | Contras |
|---|---|---|
| **A) Front de login separado no mesmo endereço do emissor** ✅ | Backoffice 100% backend; entrar uma vez e usar todos os produtos; a senha só é digitada num lugar; fluxo OIDC padrão | Exige o proxy servindo front e API no mesmo host |
| B) Cada front pede a senha e manda ao Backoffice (password grant) | Simples no começo | Cada produto refaz a tela; sem login único de verdade; grant retirado das recomendações atuais de OAuth |
| C) Telas servidas pelo próprio Backoffice (Razor) | Caminho mais curto com OpenIddict | Contradiz "só backend" |

**Escolhida: A. [Lucas, 26/11]** O front de login é publicado em `login.tarsys.com.br`, e o proxy encaminha `/connect/*`, `/.well-known/*` e `/api/*` desse mesmo host para o Backoffice. O OpenIddict roda em modo *passthrough* no endpoint de autorização: se não há sessão, redireciona para a rota do front de login; quando há, emite o código.

### 4.3 Desativação imediata com tokens validados pelos produtos
| Opção | Prós | Contras |
|---|---|---|
| Só token curto | Simples | A pessoa continua até o token vencer |
| Produto consulta o Backoffice a cada requisição (introspecção) | Revogação exata | Acopla todos os produtos ao Backoffice no ar; viola o objetivo de validar sozinho |
| **Token de 10 min + evento `AcessoRevogado` por webhook** ✅ | Na prática, imediato; produtos continuam independentes | Cada produto mantém uma pequena lista de revogações |

**Escolhida: token de 10 min + evento. [Lucas, 26/11]** Se o webhook atrasar, o limite é o vencimento do token (10 min).

### 4.4 Envio de e-mail
| Opção | Prós | Contras |
|---|---|---|
| Firebase | Já usado pela Tarsys | Só envia e-mail para usuários do Firebase Auth; a extensão de e-mail exige outro provedor por trás. Não serve |
| Gmail (SMTP) | Já existe | Limite de ~500/dia, remetente `@gmail.com`, código de segurança tende a cair no spam. Só para desenvolvimento |
| **Brevo** ✅ | Plano grátis (~300/dia), envia em nome do domínio | Mais um cadastro |
| Amazon SES | Mais barato em volume (~US$ 0,10 por mil) | Conta AWS e saída do modo de teste |
| SMTP próprio na VPS | Custo zero | Spam |

**Escolhida: interface de envio (`IEnvioEmail`), Gmail em desenvolvimento, Brevo em produção, SES se o volume crescer. A troca é só configuração. [Proposta, aceita em 26/11]** Preços citados de memória: confirmar antes de contratar. Remetente: `nao-responda@tarsys.com.br`, com SPF, DKIM e DMARC configurados no domínio. **[Proposta]**

### 4.5 Onde a empresa nasce
| Opção | Prós | Contras |
|---|---|---|
| No produto, e o Backoffice só correlaciona (código antigo) | Produto independente | Com login único, o token precisa da empresa antes de existir qualquer produto |
| **No Backoffice, e o produto recebe o id** ✅ | Uma fonte da verdade; o `tenant_id` do token é o id da empresa | Os produtos precisam de provisionamento (evento) |

**Escolhida: no Backoffice. [Proposta, do pacote de entrada]** `Empresa.Id` é o `TenantId` de todos os produtos.

## 5. Princípios (herdados do CRM e do Bot)

1. **Núcleo genérico.** Nada no código conhece segmento ou cliente. O que é do cliente vira cadastro, parâmetro ou módulo.
2. **Isolamento entre empresas.** Toda entidade de dono-empresa tem `EmpresaId`. A API de gestão usada por pessoas do cliente aplica filtro global por empresa (como o CRM). A API do staff é administrativa e auditada. Recurso de outra empresa responde 404.
3. **Módulos internos com dono.** Os módulos `Identidade` e `Gestao` têm schemas próprios (`identidade`, `gestao`) e não leem as tabelas um do outro. A comunicação é por contratos internos (interfaces) ou eventos internos. **[Lucas: módulos; Proposta: regra]**
4. **Contrato público versionado.** Tokens, configuração e eventos são contratos com o CRM e o Bot, em JSON Schema e OpenAPI, versionados como no CRM (Art. VII).
5. **Parâmetro novo preserva o comportamento atual.**
6. **Migrações só aditivas.** Expand/contract em dois deploys.
7. **Auditoria de tudo** que muda cadastro, acesso, licença ou parâmetro, e de todo login.

## 6. Visão do ecossistema

```
   navegador                                           navegador
 ┌───────────────┐   redireciona para login       ┌──────────────────────┐
 │ front do CRM  │ ─────────────────────────────▶ │ login.tarsys.com.br   │
 │ front do Bot  │ ◀───── volta com código ────── │ (front de login,      │
 └──────┬────────┘                                │  outro projeto)       │
        │ token (JWT)                             └──────────┬───────────┘
        ▼                                                    │ /api/* /connect/*
 ┌───────────────┐  valida com a chave pública   ┌───────────▼───────────────┐
 │  CRM / Bot    │ ◀──────── JWKS ────────────── │        BACKOFFICE          │
 │  (APIs)       │ ── GET configuração ────────▶ │ ┌───────────┐ ┌──────────┐ │
 │               │ ◀── webhooks assinados ────── │ │Identidade │ │ Gestao   │ │
 └───────────────┘   (TenantProvisionado,        │ └───────────┘ └──────────┘ │
                      ConfiguracaoTenantAlterada,│   banco tarsys_backoffice  │
                      AcessoRevogado)            └────────────────────────────┘
                                                   ▲ tela interna do staff
                                                   │ (outro projeto)
```

- **Identidade:** pessoas, acessos, credenciais, 2FA, sessões, tokens, clientes OIDC, modo suporte, registro de autenticação.
- **Gestao:** empresas, unidades, produtos Tarsys, módulos, planos, licenças, parâmetros, destinos de webhook.
- **Transversal:** auditoria, outbox, envio de e-mail.

## 7. Módulo Identidade

### 7.1 Conceitos
- **Pessoa:** a identidade única. Nome, e-mail (opcional para colaborador), senha (hash), estado do 2FA, bloqueio. É o usuário do ASP.NET Identity. **[Proposta]**
- **Acesso:** a ligação da pessoa com uma empresa. Código da empresa + **nome de usuário** (único dentro da empresa), situação (`Pendente | Ativo | Desativado`), **um cargo**, **as unidades** e a lista de **produtos liberados**. No MVP, uma pessoa tem um acesso. **[Proposta]**
- **Por que separar:** quando vier "uma pessoa em várias empresas", nasce um segundo acesso para a mesma pessoa, com a mesma senha e o mesmo e-mail, sem migrar dados. **[Lucas: arquitetura preparada]**
- **E-mail não é único** entre pessoas: duas pessoas podem usar o mesmo e-mail (ex.: o dono e um gerente da família). Convite, redefinição e 2FA sempre partem do acesso (código da empresa + usuário), nunca de uma busca por e-mail (`RequireUniqueEmail = false`). **[Proposta]**
- **Login:** `código da empresa + usuário` encontra o acesso, o acesso leva à pessoa, e a senha é a da pessoa.
- A **Tarsys é uma empresa no cadastro**, com código `TARSYS`. O staff é um acesso dessa empresa. **[Proposta]**

Formatos **[Proposta]**:
- Código da empresa: 3 a 20 caracteres, letras e dígitos, guardado em maiúsculas, digitado sem diferenciar maiúscula, **único e imutável** depois de criado (as pessoas memorizam).
- Nome de usuário: 3 a 30 caracteres, letras minúsculas, dígitos, `.`, `-` e `_`, único por empresa. Pode ser alterado pelo administrador (com auditoria e revogação das sessões).

### 7.2 Cargos [Lucas, 26/11]
Fixos e iguais em todos os produtos. **Cada acesso tem um cargo e uma lista de unidades que valem em todos os produtos**; por produto, só se define se a pessoa tem acesso ou não. **[Lucas, 26/11]** Cada produto define o que cada cargo pode fazer **nele** (ex.: no CRM só o Administrador configura etapas; no Bot só o Administrador conecta número). **[Proposta, aceita]**

| Cargo | Quem é | Unidades | Gerencia acessos | E-mail | 2FA |
|---|---|---|---|---|---|
| `StaffTarsys` | Equipe Tarsys (um cargo só no início) | — | Todas as empresas, pela API do staff | Obrigatório | Obrigatório |
| `Administrador` | Dono da empresa | Todas | Cria e desativa gerentes e colaboradores | Obrigatório | Obrigatório |
| `Gerente` | Cuida de uma ou mais unidades | As dele | Cria e desativa **colaboradores das unidades dele**. Não cria gerente nem mexe em unidade que não é dele **[Proposta]** | Obrigatório | Obrigatório |
| `Colaborador` | Opera no dia a dia (nome aceito em 26/11) | As incluídas | Nenhum | Opcional | Opcional |

- Por que não cargo por produto: deixaria ambíguo quem pode criar usuários e de quais unidades um gerente cuida. Se um dia for preciso, o modelo aceita um cargo por produto como sobrescrita, sem mudar o formato do token. **[Lucas, 26/11]**
- 2FA, e-mail obrigatório, tempo de sessão e gestão de acessos seguem esse cargo único.
- O `StaffTarsys` só existe na empresa `TARSYS` e só tem o produto `BACKOFFICE`. Nos outros produtos o staff entra pelo modo suporte (7.6).
- Gerente não pode dar a um colaborador uma unidade que ele mesmo não tem. Administrador não pode se rebaixar se for o último administrador ativo da empresa. **[Proposta]**

### 7.3 Fluxos de login e conta

**Login (visto do front do CRM):**
```
1. Front do CRM → GET login.tarsys.com.br/connect/authorize
      ?client_id=crm-web&response_type=code&scope=openid crm
      &redirect_uri=...&code_challenge=...&state=...
2. Sem sessão → Backoffice redireciona para a rota do front de login (com o retorno)
3. Front de login → POST /api/v1/autenticacao/entrar
      { codigoEmpresa, usuario, senha }
   → 200 { etapa: "Concluido" | "CodigoEmail" | "TrocarSenha" }
   → grava cookie de sessão (parcial, se faltar etapa)
4. Se "CodigoEmail" → POST /api/v1/autenticacao/codigo { codigo }
   Se "TrocarSenha" → POST /api/v1/autenticacao/trocar-senha { novaSenha }
5. Front de login volta para /connect/authorize → Backoffice verifica que o acesso
   tem o produto pedido liberado (escopo crm) e que a licença do produto não está
   Cancelada → emite o código
6. Front do CRM → POST /connect/token (code + code_verifier)
   → access token (JWT, 10 min) + refresh token + id token
```
- Se o acesso não tem o produto pedido liberado, ou a licença dele está `Cancelada`, o authorize devolve `error=access_denied` ao front do produto, que mostra a mensagem. Suspensa e vencida **deixam entrar**, e o produto aplica somente leitura (ADR-0009 do CRM). **[Proposta]**
- Quem já tem sessão em `login.tarsys.com.br` e abre o Bot entra sem digitar a senha (passo 2 pulado), desde que tenha o Bot liberado.

**2FA por e-mail [Lucas]:** código de 6 dígitos, válido por 10 min, no máximo 5 tentativas, reenvio liberado após 60 s. Pedido a cada novo login (sessão nova em `login.tarsys.com.br`). Sem "lembrar este computador" no MVP. **[Proposta: números e regra]** O colaborador com e-mail pode ligar o 2FA no próprio cadastro.

**Primeiro acesso com e-mail (administrador, gerente, colaborador com e-mail):** quem cria o acesso dispara um **convite** por e-mail com link de uso único, válido por 72 h. A pessoa define a senha e confirma o e-mail ao mesmo tempo. **[Proposta]**

**Primeiro acesso sem e-mail (colaborador):** o administrador ou gerente gera uma **senha provisória**, mostrada uma vez na tela, válida por 72 h e trocada obrigatoriamente no primeiro login (etapa `TrocarSenha`). **[Proposta, do pacote]**

**Esqueci a senha:** `POST /api/v1/autenticacao/esqueci-senha { codigoEmpresa, usuario }` responde **sempre 202**, exista ou não. Se o acesso tem e-mail confirmado, manda link de uso único válido por 1 h. Colaborador sem e-mail pede ao gerente uma nova senha provisória. **[Proposta]**

**Troca de senha, redefinição, mudança de cargo, mudança de unidades, mudança de usuário ou desativação:** revogam as sessões e refresh tokens daquele acesso e emitem `AcessoRevogado` (7.5). A pessoa entra de novo com os dados atualizados. **[Proposta]**

**Sair:** o front do produto chama `/connect/logout` (end session), que apaga a sessão em `login.tarsys.com.br` e revoga os refresh tokens daquela sessão.

**Política de senha [Proposta]:** mínimo de 8 caracteres (parâmetro), sem regra de símbolos obrigatórios, recusa das senhas mais comuns e da senha igual ao usuário. Hash padrão do ASP.NET Identity.

### 7.4 Tokens [Proposta]
- Emissor: `https://login.tarsys.com.br`. Chaves públicas em `/.well-known/jwks`. Access token em **JWT assinado e não criptografado** (no OpenIddict, desligar a criptografia padrão do access token), para os produtos validarem sozinhos.
- **Fronts web:** Authorization Code + PKCE, clientes públicos (`crm-web`, `bot-web`, `backoffice-web`). Refresh token **rotativo** (uso único; reuso detectado revoga a família).
- **Integrações entre sistemas:** client credentials, **uma credencial por empresa e por produto**, com escopo `<produto em minúsculas>.integracao` (ex.: `tarsysbot.integracao` para o CRM daquela empresa chamar o Bot). O token leva `tenant_id` da empresa dona da credencial e `aud` do produto chamado. **[Definido na 009]** ([token.md](../contratos/token.md))
- **Serviço chamando o Backoffice** (configuração): client credentials, uma credencial por produto (`crm-api`, `bot-api`), escopo `backoffice.configuracao`. Isso substitui a "API key por serviço" do spec do CRM §6.1 e resolve o item que lá estava como [Builder].
- Access token: **10 min** (parâmetro).

Conteúdo do access token (pequeno):

| Claim | Valor |
|---|---|
| `iss`, `iat`, `exp`, `jti` | padrão |
| `aud` | produto do token: `CRM`, `TARSYSBOT` ou `BACKOFFICE` |
| `sub` | `AcessoId` (o usuário, do ponto de vista do produto) |
| `pessoa_id` | `PessoaId` |
| `tenant_id` | `EmpresaId` (é o `TenantId` dos produtos; o CRM já lê `tenant_id`, §8.1) |
| `name` | nome da pessoa |
| `preferred_username` | nome de usuário |
| `cargo` | cargo do acesso (igual em todos os produtos) |
| `unidades` | lista de ids das unidades do acesso, ou `"*"` (todas, para o Administrador) |
| `amr` | `["pwd"]` ou `["pwd","otp"]` |
| `act` | só no modo suporte: `{ "sub": <AcessoId do staff>, "name": ..., "suporte_id": <SessaoSuporteId> }` (formato do RFC 8693) |

- Os produtos criam ou atualizam um **registro local do usuário** (id = `sub`, nome) no primeiro uso do token, para guardar "quem fez" e "responsável". Não há evento de usuário criado. **[Proposta]**

### 7.5 Sessões e revogação [Lucas, 26/11]
| Parâmetro | Padrão | Mín–máx |
|---|---|---|
| `auth.tokenAcesso.minutos` | 10 | 5–15 |
| `auth.sessao.colaborador.maximoHoras` (o turno) | 12 | 1–16 |
| `auth.sessao.colaborador.ociosoMinutos` | 120 | 5–240 |
| `auth.sessao.privilegiada.maximoHoras` (Administrador, Gerente, Staff) | 12 | 1–12 |
| `auth.sessao.privilegiada.ociosoMinutos` | 30 | 5–60 |
| `auth.codigoEmail.validadeMinutos` | 10 | 5–15 |
| `auth.bloqueio.tentativas` / `auth.bloqueio.minutos` | 5 / 15 | 3–10 / 5–60 |
| `auth.senhaProvisoria.validadeHoras` / `auth.convite.validadeHoras` | 72 / 72 | 1–168 |
| `auth.senha.tamanhoMinimo` | 8 | 8–64 |
| `auth.suporte.duracaoMinutos` | 60 | 15–240 |

Números de máximo de sessão privilegiada e faixas: **[Proposta]**. Os demais padrões: **[Lucas, 26/11]**.

> **Sessão por produto [Lucas, 21/12; feita na 011]:** cada produto pode ter um **perfil de sessão** (token, ocioso e máximo por cargo), definido só pelo staff em `PUT /api/v1/produtos/{codigo}/sessao`. Campo vazio herda o parâmetro da empresa ou do Sistema. Tetos: 7 dias de ocioso e 30 dias de máximo; token de 5 a 15 min. Vale o produto do token (`aud`) e o cargo do acesso. O token de serviço não muda. O `GET /api/v1/autenticacao/sessao` segue os parâmetros do Sistema; o authorize de um front de produto segue o perfil desse produto. Ver a [feature 011](roadmap-features.md#011--sessão-e-token-por-produto-lucas-2112).

- **Sem mexer no código [Lucas]:** são `ParametroDefinicao` do próprio Backoffice (seção 8.3), com padrão no nível Sistema e sobrescrita por empresa feita **só pelo staff**. Valor fora da faixa é recusado. **[Proposta]**
- **"Ocioso"** = tempo sem renovar o token. O refresh token tem validade deslizante igual ao ocioso e validade absoluta igual ao máximo. A sessão em `login.tarsys.com.br` segue a mesma regra. **[Proposta]**
- **Regra para os fronts (contrato entre projetos):** o front do produto só renova o token quando houve ação da pessoa (clique, digitação, navegação) desde a última renovação. Renovar em segundo plano sem atividade anularia o tempo ocioso. Essa regra entra no guia de integração dos fronts. **[Proposta]**
- **Implementação no OpenIddict (nota para o plano):** a validade deslizante vem dos refresh tokens rotativos; o máximo absoluto exige guardar o início da sessão numa claim e conferir no handler do token; validades por cargo e por empresa são definidas por principal. **[Builder: detalhe]**
- **Revogação imediata:** ao desativar ou alterar um acesso (7.3), o Backoffice revoga os refresh tokens no OpenIddict e grava na outbox o evento `AcessoRevogado { tenantId, acessoId, revogadoEm, motivo }`. O produto guarda `acessoId → revogadoEm` (em memória e no banco) e **recusa todo token desse `sub` com `iat` anterior a `revogadoEm`**, respondendo 401 `NAO_AUTORIZADO`. A comparação é feita em **segundos inteiros** (`iat` não tem fração): o Backoffice publica `revogadoEm` truncado para o segundo, e o produto recusa `iat < revogadoEm`, para não recusar o token novo emitido no mesmo segundo. A entrada pode ser apagada depois de `revogadoEm + validade máxima do token`. **[Proposta]**
- **Empresa desativada:** o Backoffice revoga todos os refresh tokens da empresa e emite `ConfiguracaoTenantAlterada`; a configuração passa a trazer `empresa.ativa = false`, e o produto recusa **toda** requisição daquele tenant (401 `NAO_AUTORIZADO`) sem precisar de um evento por acesso. **[Proposta]**
- **Licença cancelada:** a renovação de token para aquele produto é recusada, e o produto já bloqueia tudo pela configuração (ADR-0009 do CRM). Suspensa ou vencida: nada muda na sessão; o produto aplica somente leitura. **[Proposta]**
- **Sair:** o logout apaga a sessão de `login.tarsys.com.br` e revoga os refresh tokens de **todos os produtos** abertos naquela sessão. Para isso, cada autorização do OpenIddict guarda o id da sessão de login. **[Proposta]**

### 7.6 Modo suporte do staff [Definido na 006, ADR-0011 aceita]
- O staff entra no Backoffice com o próprio acesso (empresa `TARSYS`, 2FA obrigatório).
- Para atuar num cliente, abre uma **sessão de suporte**: `POST /api/v1/suporte/sessoes { empresaId, produto, motivo }`. O motivo é obrigatório. A sessão dura `auth.suporte.duracaoMinutos` e pode ser encerrada antes.
- O front do produto inicia o login com o parâmetro `suporte_sessao_id`. O authorize confere a sessão do staff e a sessão de suporte ativa e emite um token com `tenant_id` do cliente, `cargo = Administrador`, `unidades = "*"` e a claim `act` identificando o staff.
- O `sub` do token de suporte é o `AcessoId` do próprio staff (empresa `TARSYS`). O produto cria o registro local desse usuário marcado como suporte (nome "Fulano (Suporte Tarsys)"), e ele nunca conta para `MaxUsuarios`. **[Proposta]**
- O produto grava na própria auditoria o `act` junto com cada ação, e o cliente vê no produto o que a Tarsys fez. O Backoffice guarda todas as sessões de suporte (quem, empresa, produto, motivo, início, fim). **[Proposta]** Uma tela para o cliente ver as sessões de suporte fica para depois. **[Proposta]**
- **Definido na 006 [Lucas, 06/12]:** sessão de 60 min (`auth.suporte.duracaoMinutos` do Sistema), uma ativa por staff, empresa e produto (409), qualquer staff encerra, só `crm-web` e `bot-web` aceitam `suporte_sessao_id`, licença suspensa entra e cancelada recusa. Nenhum token de suporte passa do fim previsto; encerrar antes (manual ou revogação do acesso do staff) publica `AcessoRevogado` com `motivo = SuporteEncerrado` só para o produto da sessão. Detalhes: [spec 006](../../specs/006-modo-suporte-staff/spec.md), [token](../contratos/token.md), [fluxo 15](../front/15-modo-suporte-staff.md).

### 7.7 Segurança da tela de login [Proposta, do pacote]
- **Mensagem única** para empresa inexistente, usuário inexistente, senha errada, acesso desativado ou bloqueado: `CREDENCIAIS_INVALIDAS`. O tempo de resposta não pode denunciar qual foi (calcular hash mesmo quando o acesso não existe).
- **Bloqueio temporário** da pessoa após `auth.bloqueio.tentativas` erros seguidos, por `auth.bloqueio.minutos`. A resposta continua `CREDENCIAIS_INVALIDAS`. Se a pessoa tem e-mail, recebe um aviso.
- **Limite por IP** nos endpoints de autenticação (rate limiting do ASP.NET Core), respondendo 429 `MUITAS_TENTATIVAS`. Limites exatos: **[Builder]**.
- **Registro de autenticação** (`identidade.RegistroAutenticacao`): todo login (sucesso ou falha, com motivo interno), código enviado, troca e redefinição de senha, revogação, entrada e saída de modo suporte. Guarda data, acesso (se identificado), IP, user agent e `CorrelationId`. Nunca guarda senha nem código.
- Cookie de sessão em `login.tarsys.com.br`: httpOnly, Secure, `SameSite=Lax` (precisa sobreviver ao redirecionamento de volta). Proteção contra CSRF na API de login (antiforgery). **[Proposta]**
- CORS do endpoint `/connect/token` liberado só para as origens cadastradas de cada cliente OIDC. O OpenIddict não faz isso sozinho: uma política de CORS do ASP.NET Core lê as origens dos clientes cadastrados. **[Proposta]**

### 7.8 API do módulo Identidade (v1)
**Para o front de login** (mesmo host, sem CORS):
- `POST /api/v1/autenticacao/entrar`, `/codigo`, `/codigo/reenviar`, `/trocar-senha`, `/esqueci-senha`, `/redefinir-senha`, `/ativar` (convite), `/sair`
- `GET /api/v1/autenticacao/sessao` (quem está logado e qual etapa falta)

**OIDC (OpenIddict):** `/.well-known/openid-configuration`, `/.well-known/jwks`, `/connect/authorize`, `/connect/token`, `/connect/logout`, `/connect/revoke`.

**Gestão de acessos pelo cliente** (Administrador e Gerente, conforme 7.2) **[Proposta]**:
- A tela é a área **"Minha empresa"** do próprio front de `login.tarsys.com.br`, igual para todos os produtos. **[Lucas, 26/11]** Ela é um cliente OIDC (`conta-web`) que pede `aud = BACKOFFICE` com escopo `backoffice.acessos`. O authorize libera esse cliente para Administrador e Gerente de qualquer empresa (não exige o produto `BACKOFFICE` liberado) e recusa Colaborador. Os fronts do CRM e do Bot só põem um link para essa área.
- `GET/POST /api/v1/acessos`, `PUT /api/v1/acessos/{id}` (cargo, unidades e produtos liberados), `POST /api/v1/acessos/{id}/desativar | reativar | senha-provisoria | reenviar-convite`
- Filtro global por `tenant_id` do token, como no CRM. Gerente só vê e altera colaboradores das unidades dele.
- Um gerente pode desativar qualquer colaborador que tenha **pelo menos uma** unidade dele; só pode alterar as unidades dele na lista do colaborador. **[Proposta]**

**Staff** (`aud = BACKOFFICE`, cargo `StaffTarsys`): os mesmos endpoints de acessos sob `/api/v1/empresas/{empresaId}/acessos`, mais `suporte/sessoes` (**implementado na 006**: `POST` abre, `GET` lista e consulta, `POST /{id}/encerrar`) e consulta do registro de autenticação.

## 8. Módulo Gestao

### 8.1 Entidades
Revisão das entidades do spec do CRM §7.2 para o modelo com login único. **[Proposta, sobre a base do CRM]**

- **Empresa** (é o tenant): `Codigo` (7.1), Nome, NomeFantasia (opcional), Documento (CNPJ/CPF, opcional no trial), ContatoResponsavel, `FusoHorario` (IANA, padrão `America/Araguaina`), Segmento (texto, só para relatório interno e **nunca** usado em regra), Status (`Ativa | Desativada`), CriadoEm. `Id` = `TenantId` em todos os produtos.
- **Unidade** (a "loja"): EmpresaId, Nome, Ativa. Toda empresa tem pelo menos uma. O nome no código e nos contratos é **Unidade**, como no CRM; "loja" é só como falamos. **[Proposta]** `Unidade.Id` é o mesmo id usado pelos produtos.
- **ProdutoTarsys:** cadastro do staff, não lista em código **[Definido na 010]**. Código, nome, prefixo dos módulos (ex.: `AGRO.`) e se é licenciável. O seed traz `BACKOFFICE` (não licenciável), `CRM` e `TARSYSBOT`; os demais nascem por `POST /api/v1/produtos`. Código e prefixo não mudam depois de criados e não há exclusão ([contrato](../contratos/produtos-api.openapi.yaml)).
- **Modulo:** pertence a um produto. Código estável (ex.: `CRM.FUNIL`, `BOT.CORE`, `BOT.CAMPANHAS`), nome, descrição. O código é o contrato com as APIs. Módulo novo nasce por `POST /api/v1/produtos/{produto}/modulos`, com o prefixo do produto; não entra sozinho em nenhum plano. **[Definido na 010; antes, catálogo fixo por migração, Lucas, 07/12]**

> **Lançar um produto novo (sem mudar código) [Definido na 010].** Exemplo com o produto `AGRO`:
> 1. O staff cria o produto: `POST /api/v1/produtos` com código `AGRO`, nome e prefixo `AGRO.`.
> 2. Cria os módulos: `POST /api/v1/produtos/AGRO/modulos`, pelo menos `AGRO.CORE`.
> 3. Cria o plano (com `AGRO.CORE`) e o preço, e depois a licença da empresa.
> 4. No `appsettings` (ou nas variáveis de ambiente) do Backoffice: `Oidc:Clientes:agro-web` (público) e `Oidc:Clientes:agro-api` (confidencial), cada um com `Produto = AGRO` e seus escopos; `Outbox:Destinos:AGRO` (URL e segredo do webhook); `Suporte:UrlEntrada:AGRO` (para o modo suporte abrir o produto).
> 5. O token do front sai com `aud = AGRO` e o serviço lê a configuração com `GET /api/v1/tenants/{id}/configuracao?produto=AGRO`. Cliente OIDC sem `Produto` tem o login recusado (e a subida registra erro no log).
- **Plano:** pertence a um produto. Código, nome, situação (`Ativo | Arquivado`), módulos incluídos (sempre com o `*.CORE`), limites padrão e valores padrão de parâmetros. Catálogo de limites fixo: `MaxUsuarios`, `MaxUnidades`, `MaxInstancias`, `MaxMensagensMes`. Mudar um plano vale na hora para todas as licenças dele, sem versão de plano. **[Lucas, 07/12]** Preço mensal em centavos (opcional; sem preço não cobra) **[Definido na 008]**.
- **Licenca:** Empresa + Produto + Plano. Status `Trial | Ativa | Suspensa | Cancelada`, `ValidaDe`, `ValidaAte`, limites que sobrescrevem os do plano. No máximo **uma licença vigente por produto**. "Produto contratado" = ter licença não cancelada. As licenças anteriores à 007 ganharam planos legados (todos os módulos, sem limites). **[Lucas, 07/12]**
- **ModuloEmpresa** (exceção): liga ou desliga um módulo para uma empresa, por cima do plano.
- **Cobrança** **[Definido na 008]**: **PrecoExtra** (produto + limite ou módulo + preço unitário); na **Licenca**, dia de vencimento, próximo vencimento, isenção (motivo, até) e motivo da suspensão (`Staff | Inadimplencia`); **Fatura** por licença e ciclo (itens congelados, total em centavos, situação `Aberta | Vencida | Paga | Cancelada`, conferir), com **CobrancaGateway** (Pix no Mercado Pago) e **PagamentoFatura** (gateway ou manual). Detalhe: [data-model da 008](../../specs/008-cobranca-e-gateway/data-model.md).
- **ParametroDefinicao:** `Chave`, `Tipo` (`bool | int | decimal | string | enum | json`), `ValorPadrao`, `Modulo` dono (inclui módulos internos do Backoffice, como `BACKOFFICE.AUTH`), `EscoposPermitidos` (`Sistema | Plano | Empresa | Unidade`), `Descricao`, validação (mín/máx, valores do enum).
- **ParametroValor:** Definição + Escopo + EscopoId + Valor.
- **DestinoWebhook:** produto consumidor, URL, segredo (referência ao secret de ambiente, nunca o valor no banco), ativo. Um por produto no MVP. **[Proposta]**
- **Auditoria** (transversal): quem (acesso, e `act` se em suporte), quando, entidade, id, ação, antes e depois (JSON). Gravada por interceptor do EF Core em todas as entidades dos dois módulos.

### 8.2 Resolução de parâmetros
Cascata **Unidade → Empresa → Plano → Sistema**, como no CRM §7.3 (lá "Tenant" = Empresa). O Backoffice resolve Sistema, Plano e Empresa e envia o valor resolvido com os `EscoposPermitidos`. O nível Unidade **continua guardado no CRM** (`core.ParametroUnidade`), como já decidido lá. Agora o Backoffice conhece as unidades, então trazer esse nível para cá é uma evolução possível, sem pressa. **[Proposta]**

Os parâmetros `auth.*` (7.5) são do módulo `BACKOFFICE.AUTH`, com escopos `Sistema | Empresa`.

### 8.3 API do módulo Gestao (v1)
**Staff** (`aud = BACKOFFICE`):
- CRUD: empresas, unidades, planos (arquivar em vez de excluir), licenças, exceções de módulo, definições e valores de parâmetro, credenciais de integração (client credentials por empresa e produto; o segredo aparece uma vez). **Módulos e produtos só leitura** (catálogo por migração) **[Lucas, 07/12]**; destinos de webhook por configuração (004).
- Ações: `POST /api/v1/empresas/{id}/produtos/{produto}/provisionar` (cria a licença e emite `TenantProvisionado`), `POST /api/v1/licencas/{id}/suspender | reativar | cancelar`, `POST /api/v1/empresas/{id}/desativar | reativar`.
- Ao criar a empresa, o staff informa o primeiro Administrador (nome, usuário, e-mail), e o convite sai na hora.
- Consulta de auditoria com filtros (empresa afetada, entidade, período, quem): `GET /api/v1/auditoria` e `/{id}`, só leitura **[Definido na 009]**. Nos registros anteriores à 009 a empresa é a de quem fez a ação.

**Serviços** (client credentials, escopo `backoffice.configuracao`):
- `GET /api/v1/tenants/{tenantId}/configuracao?produto=CRM` (seção 9.1). O caminho usa `tenants` porque já é o contrato publicado no CRM (§6.1 e ADR-0003). **[Proposta]**

### 8.4 Limites aplicados no próprio Backoffice
`MaxUsuarios` da licença de cada produto é verificado **ao liberar o produto** para um acesso (criar, acrescentar o produto, reativar; por qualquer rota, inclusive o staff) e `MaxUnidades` (o menor entre as licenças não canceladas) ao criar ou reativar unidade: 422 `LIMITE_LICENCA_ATINGIDO`. Baixar um limite não tira nada de ninguém. Os demais limites (`MaxInstancias`, `MaxMensagensMes`) são medidos e aplicados pelo produto. **[Lucas, 07/12; Definido na 007]**

## 9. Contratos com os produtos

### 9.1 Configuração da empresa por produto
`GET /api/v1/tenants/{tenantId}/configuracao?produto=TARSYSBOT` → 200 com `ETag`; `If-None-Match` → 304.
```json
{
  "tenantId": "…", "produto": "TARSYSBOT", "versao": "W/\"42\"", "geradoEm": "2026-12-10T12:00:00Z",
  "empresa": { "codigo": "TROPIGAS", "nome": "…", "fusoHorario": "America/Araguaina", "ativa": true },
  "licenca": { "status": "Ativa", "plano": "BOT_INICIAL", "validaDe": "…", "validaAte": "…" },
  "modulos": ["BOT.CORE", "BOT.AUTOMACOES"],
  "limites": { "MaxInstancias": 5, "MaxUsuarios": 10, "MaxMensagensMes": 3000 },
  "parametros": [ { "chave": "bot.envios.bloqueioPercentual", "valor": 120, "escoposPermitidos": ["Sistema","Plano","Tenant"] } ],
  "unidades": [ { "id": "…", "nome": "Loja Centro", "ativa": true } ]
}
```
- Mesmo formato que o `LocalConfiguracaoProvider` do CRM e do Bot já usa; o schema canônico vai para `docs/contratos/configuracao.v1.schema.json`. **[Proposta]**
- Os produtos mantêm cache (5 min) e snapshot persistido, e continuam funcionando com o último snapshot se o Backoffice cair (ADR-0003 do CRM).

### 9.2 Eventos (webhook assinado, outbox, mesmo transporte do CRM: `crm-server/docs/contratos/webhooks.md`)
| Evento | Quando | Efeito no produto |
|---|---|---|
| `TenantProvisionado` **v2** | Produto provisionado para a empresa | Cria o tenant local com o id da empresa, as unidades e as listas padrão. **Não cria usuário**: usuários vêm do token (7.4) |
| `ConfiguracaoTenantAlterada` v1 (sem mudança) | Licença, módulos, limites, parâmetros, unidades ou dados da empresa mudaram | Invalida o cache e relê a configuração |
| `AcessoRevogado` v1 (novo) | Acesso desativado ou alterado, senha trocada, empresa desativada | Recusa tokens do `acessoId` emitidos antes de `revogadoEm` |

- `TenantProvisionado` v2: tira o bloco `admin` (o administrador agora nasce no Backoffice) e acrescenta `codigo`, `fusoHorario` e `unidades[]`. Como a v1 ainda não foi implementada em nenhum produto, a v1 é marcada como descontinuada antes de ter consumidor. **[Proposta]**
- `AcessoRevogado` v1: `eventId`, `eventType`, `version`, `occurredAt`, `tenantId`, `correlationId`, `acessoId`, `revogadoEm`, `motivo` (`Desativado | Alterado | SenhaAlterada`). `revogadoEm` truncado para o segundo (7.5). Empresa desativada não gera este evento (7.5).
- Um evento por produto licenciado da empresa. `AcessoRevogado` vai para todos os produtos que o acesso tinha liberados.

### 9.3 Erros novos (ProblemDetails, catálogo do CRM)
| `code` | HTTP | Quando |
|---|---|---|
| `CREDENCIAIS_INVALIDAS` | 401 | Login recusado, por qualquer motivo (7.7) |
| `CODIGO_INVALIDO` | 401 | Código do 2FA errado ou vencido |
| `MUITAS_TENTATIVAS` | 429 | Limite por IP ou reenvio antes do tempo; com `Retry-After` |
| `LINK_INVALIDO` | 410 | Convite ou redefinição vencido ou já usado |
| `CODIGO_EMPRESA_DUPLICADO` | 409 | Código da empresa já existe |
| `USUARIO_DUPLICADO` | 409 | Nome de usuário já existe na empresa |
| `CARGO_NAO_PERMITIDO` | 403 | Gerente tentando criar gerente, dar unidade que não tem, ou rebaixar o último administrador |
| `PARAMETRO_FORA_DA_FAIXA` | 422 | Valor de parâmetro fora do mín/máx |

## 10. Dados (schemas no banco `tarsys_backoffice`)
**identidade:** tabelas do ASP.NET Identity (Pessoa), `Acesso` (com o cargo), `AcessoUnidade`, `AcessoProduto` (produtos liberados), `CodigoVerificacao`, `TokenUsoUnico` (convite, redefinição), `SessaoSuporte`, `RegistroAutenticacao`, tabelas do OpenIddict (aplicações, autorizações, tokens, escopos).
**gestao:** `Empresa`, `Unidade`, `ProdutoTarsys`, `Modulo`, `Plano`, `PlanoModulo`, `Licenca`, `ModuloEmpresa`, `ParametroDefinicao`, `ParametroValor`, `DestinoWebhook`.
**comum:** `Auditoria`, `OutboxMensagem`.

`Acesso` guarda `EmpresaId` e `AcessoUnidade` guarda `UnidadeId` como ids, sem chave estrangeira entre schemas. O módulo Identidade consulta empresa, unidade e licença pela interface interna `IGestaoConsulta`. **[Proposta]**

## 11. Infraestrutura
- Docker Compose na VPS: Backoffice, CRM, Bot, Postgres (um database por API), front de login e fronts dos produtos. **[Proposta, como no CRM]**
- Proxy com TLS (ferramenta: **[Builder]**): `login.tarsys.com.br` serve o front de login e encaminha `/api/*`, `/connect/*` e `/.well-known/*` ao Backoffice. Os outros nomes (`crm.`, `bot.`, APIs, painel interno) ficam para o builder. **[Builder]**
- **Chaves de assinatura** dos tokens: certificado X.509 guardado fora da imagem (volume ou secret), com rotação que publica a chave nova no JWKS antes de usá-la. Chaves do Data Protection do ASP.NET persistidas (senão todo restart derruba as sessões). **[Proposta]**
- Logs com `EmpresaId`, `AcessoId` e `CorrelationId`; nunca senha, código, token ou segredo.

## 12. Impacto nos outros projetos
- **CRM, ADR-0007** ("autenticação JWT própria, refresh em cookie"): substituída por uma ADR nova "Login único pelo Backoffice". O CRM deixa de ter Identity, passa a validar o JWT do Backoffice e a tratar `AcessoRevogado`.
- **CRM, visão §7.1 e §8.2:** perfis `Administrador`/`Usuario` viram os cargos da seção 7.2 (o `Usuario` do CRM vira `Colaborador`, mais `Gerente`). O convite do admin sai do CRM.
- **CRM, visão §6.1:** API key por serviço vira client credentials (7.4).
- **CRM, §7.3:** "o Backoffice não conhece os IDs das unidades" deixa de valer: as unidades nascem no Backoffice, e `core.Unidade` do CRM passa a ser criada a partir de `TenantProvisionado` v2 e `ConfiguracaoTenantAlterada`, com o mesmo id.
- **Contratos:** `TenantProvisionado` v2 e `AcessoRevogado` v1 entram em `docs/contratos/eventos/` dos três repositórios.
- **TarsysBot, feature 001** (tenants, usuários, staff e configuração em modo local): usuários e staff vêm do token; o modo local continua só para a configuração.
- **Modo local até o Backoffice ficar pronto:** os produtos podem aceitar um emissor de desenvolvimento com o mesmo formato de token. **[Proposta]**

## 13. Ordem de construção
Proposta de features no Spec Kit (`specs/NNN-nome/`) **[Proposta]**:

| # | Feature | Entrega |
|---|---|---|
| 001 | Fundação: solução, pipeline CQRS, auditoria, outbox, envio de e-mail, parâmetros `auth.*` | Dezembro |
| 002 | Cadastro mínimo do staff: empresa, unidades, produtos, licença simples (sem planos completos) | Dezembro |
| 003 | Login: pessoa, acesso, senha, 2FA, convite, senha provisória, sessões, OIDC, staff | **Dezembro (entrega principal)** |
| 004 | Contrato com os produtos: configuração, `TenantProvisionado` v2, `ConfiguracaoTenantAlterada`, `AcessoRevogado` | Dezembro |
| 005 | Gestão de acessos pelo Administrador e Gerente (API da área "Minha empresa") | Antes do piloto (janeiro) |
| 006 | Modo suporte do staff | Antes do piloto (janeiro) |
| 007 | Planos, módulos, exceções e parâmetros completos | Depois |
| 008 | Cobrança e gateway de pagamento (modelo híbrido do Bot) | Depois |
| — | Futuro: self-service, TOTP, pessoa em várias empresas, tela de sessões de suporte para o cliente | Previsto |

No front (outro projeto), em dezembro: tela de login (com código, primeiro acesso, troca e redefinição de senha) e tela interna simples de cadastro. **[Lucas]** Até janeiro: a área "Minha empresa". **[Proposta]**

## 14. Decisões tomadas pelo Claude (para revisar)
Todas as marcadas **[Proposta]**. As principais: separar Pessoa de Acesso; Tarsys como empresa `TARSYS`; código da empresa imutável; e-mail não único; `sub` do suporte = acesso do staff; renovação de token só com atividade; empresa desativada bloqueada pela configuração, sem evento por acesso; gerente não cria gerente; `sub` = `AcessoId`; registro local do usuário nos produtos a partir do token; `AcessoRevogado` com corte por `iat`; toda alteração de acesso revoga as sessões; 2FA a cada novo login, sem "lembrar computador"; convite de 72 h e senha provisória de 72 h; staff em suporte entra como Administrador com `act`; `TenantProvisionado` v2 sem admin; nome "Unidade" no código; caminho `/tenants/` mantido no contrato de configuração; parâmetros `auth.*` só o staff altera; licença suspensa deixa entrar e cancelada não.

## 15. Deixado para o builder
Ferramenta de proxy/TLS e nomes de subdomínio além de `login.`; limites exatos de rate limiting; estrutura exata das pastas das slices; formato do log de autenticação além dos campos citados; biblioteca de lista de senhas comuns (perguntar antes de adicionar NuGet); estratégia exata de rotação de chave.

## 16. Perguntas ainda abertas
Nenhuma. As duas que sobraram da revisão (cargo por produto e tela de gestão de usuários) foram decididas pelo Lucas em 26/11 (seções 7.2 e 7.8).

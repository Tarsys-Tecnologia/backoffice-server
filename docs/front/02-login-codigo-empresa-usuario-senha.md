# 02 — Login com código da empresa, usuário e senha

Fontes: [visão §7.1, §7.3, §7.7](../produto/visao-e-arquitetura.md), [ADR-0005](../adr/0005-login-por-codigo-da-empresa-e-pessoa-separada-de-acesso.md). Comum: [00 — Referência](00-referencia-comum.md) (§2 cookies, §3 CSRF, §5 erros, §6 limites).

## Em resumo (leia isto primeiro)

- **`login.tarsys.com.br` é um endereço só, com duas coisas dentro.** As **telas** do login (o front de login, projeto separado) e, atrás de um proxy no mesmo host, a **API do Backoffice** (`/api/*`, `/connect/*`, `/.well-known/*`) ([ADR-0003](../adr/0003-tela-de-login-separada-no-host-do-emissor.md)). Para o navegador é tudo a mesma origem: por isso não há CORS nem cookie de terceiros em produção.
- **A pessoa normalmente não começa no login.** Ela abre o produto (ex.: `crm.tarsys.com.br`). O produto vê que não tem token e manda o navegador para o Backoffice (`/connect/authorize`). Sem sessão, o Backoffice manda para a tela `/entrar` **com um `retorno`**. Depois do login, a tela devolve a pessoa por esse `retorno` e o Backoffice a manda de volta ao produto com um código, que o produto troca por tokens.
- **O front de login não escolhe produto nem empresa.** A **empresa** (tenant) é a do **código da empresa** digitado: um acesso pertence a uma empresa só. O **produto** é quem pediu o login (o `client_id` dentro do `retorno`). Quem decide se a pessoa pode entrar naquele produto é o Backoffice, no authorize.
- **O front de login não recebe nem guarda token.** Ele só cria a **sessão do login** (cookie `tarsys.sessao`, httpOnly, gravado pelo Backoffice). Quem recebe `access_token` e `refresh_token` é o front do **produto**, na rota `/callback` dele ([01](01-entrar-num-produto-oidc.md)).
- **Logou uma vez, entra em todos.** Enquanto a sessão do login valer, abrir outro produto (o Bot depois do CRM, ou a "Minha empresa") passa pelo Backoffice **sem mostrar tela nenhuma**. Trocar de produto = abrir o endereço do outro produto ([abaixo](#trocar-de-produto-cliente-com-mais-de-um-produto)).
- **O staff entra igual**, pelo painel do staff; nos produtos dos clientes ele entra pelo modo suporte ([abaixo](#e-o-staff-da-tarsys)).

## Quando acontece

| Como a pessoa chegou em `/entrar` | `retorno` | O que acontece no fim |
|---|---|---|
| **Caso normal:** abriu um produto (CRM, Bot, "Minha empresa", painel do staff) sem token, e o Backoffice redirecionou (fluxo 01, passo 3) | `/connect/authorize?client_id=...` | Navegar para o `retorno` → o Backoffice devolve a pessoa ao produto com `code` → o produto troca por tokens |
| Digitou `login.tarsys.com.br` direto, ou clicou em **Entrar** depois de ativar o convite ([04](04-primeiro-acesso-por-convite.md)) ou redefinir a senha ([06](06-esqueci-a-senha-e-redefinicao.md)) | ausente | Estado `entrou`: página "Você entrou como…" com links para os produtos e "Minha empresa" ([abaixo](#sem-retorno-a-página-você-entrou)) |
| Já tem sessão completa (logou há pouco em outro produto) | qualquer | **Normalmente nem chega aqui:** o authorize passa direto. Se chegar (ex.: abriu `/entrar` de novo), o `GET /sessao` responde `autenticado: true` e a tela segue sem pedir senha |

## Quem já tem cadastro: o login do dia a dia

"Cadastro pronto" = o acesso está **Ativo** (a pessoa já ativou o convite, ou já trocou a senha provisória). Convite e primeiro acesso são outro fluxo ([04](04-primeiro-acesso-por-convite.md)); aqui é o login de todo dia.

### Diagrama completo (do produto até a API do produto)

Exemplo com o CRM e uma Gerente (que precisa do código por e-mail). Para um Colaborador sem 2FA, as mensagens 10 a 14 viram uma só: o `entrar` já responde `{ etapa: "Concluido" }`.

```mermaid
sequenceDiagram
    autonumber
    actor P as Pessoa
    participant FP as Front do CRM<br/>(crm.tarsys.com.br)
    participant FL as Front de login<br/>(login.tarsys.com.br)
    participant BO as Backoffice<br/>(login.tarsys.com.br/api e /connect)
    participant E as E-mail
    participant API as API do CRM

    P->>FP: abre crm.tarsys.com.br
    FP->>FP: sem token: gera code_verifier, state, nonce (sessionStorage)
    FP->>BO: navegador vai para GET /connect/authorize?client_id=crm-web&...
    BO->>BO: sem cookie tarsys.sessao válido
    BO-->>FL: 302 /entrar?retorno=%2Fconnect%2Fauthorize%3F...
    FL->>BO: GET /api/v1/autenticacao/sessao
    BO-->>FL: 200 { autenticado:false, etapa:null, csrf } + cookie tarsys.csrf
    P->>FL: código da empresa, usuário, senha
    FL->>BO: POST /api/v1/autenticacao/entrar (X-CSRF-TOKEN)
    BO->>E: código de 6 dígitos
    BO-->>FL: 200 { etapa:"CodigoEmail", emailMascarado } + cookie tarsys.sessao (parcial)
    P->>FL: digita o código
    FL->>BO: POST /api/v1/autenticacao/codigo (fluxo 03)
    BO-->>FL: 200 { etapa:"Concluido" } (sessão completa)
    FL->>BO: navegador vai para o retorno: GET /connect/authorize?...
    BO->>BO: sessão completa + crm liberado no acesso + licença do CRM não Cancelada
    BO-->>FP: 302 crm.tarsys.com.br/callback?code=...&state=...
    FP->>FP: confere state
    FP->>BO: POST /connect/token (code + code_verifier)
    BO-->>FP: 200 { access_token, refresh_token, id_token, expires_in:600 }
    FP->>FP: confere nonce; access_token em memória, refresh em sessionStorage
    FP->>API: GET ... Authorization: Bearer <access_token>
    API-->>FP: 200 (dados só da empresa tenant_id do token)
```

### Passo a passo, em linguagem de tela

1. **No produto.** A pessoa abre o CRM. O front do CRM não acha token guardado e redireciona o navegador (não é `fetch`) para `/connect/authorize` ([01](01-entrar-num-produto-oidc.md)).
2. **No Backoffice.** Não há sessão do login neste navegador: resposta `302` para `https://login.tarsys.com.br/entrar?retorno=<o authorize, codificado>`.
3. **Na tela de login.** O front chama `GET /sessao` (pega o `csrf`), mostra o formulário e a pessoa digita **código da empresa, usuário e senha**. Dica: o código da empresa pode vir preenchido do `localStorage` (só ele).
4. **`POST /entrar`.** Senha certa: o Backoffice grava o cookie `tarsys.sessao` e diz a próxima etapa:
   - `Concluido` → passo 6;
   - `CodigoEmail` → tela do código ([03](03-codigo-por-email-2fa.md)). Obrigatório para **Administrador, Gerente e Staff** em **todo** login novo, e para o Colaborador que ligou o 2FA;
   - `TrocarSenha` → tela de nova senha ([05](05-senha-provisoria-e-troca-obrigatoria.md)). Só quando alguém gerou senha provisória.
5. Depois do código (ou da troca), a etapa vira `Concluido`.
6. **Fim do trabalho do front de login:** `window.location.assign(retorno)` (navegação inteira, não `fetch`, porque o Backoffice responde com redirecionamento). Só se o `retorno` começar com `/connect/authorize?`.
7. **De volta no Backoffice.** Agora há sessão completa. O Backoffice confere se **este acesso tem este produto liberado** e se a **licença do produto não está Cancelada**, e redireciona para `https://crm.tarsys.com.br/callback?code=...&state=...`. Se não pode: `?error=access_denied` (o CRM mostra "Você não tem acesso a este produto" + **Sair**).
8. **No callback do produto.** O front do CRM confere o `state`, troca o `code` no `POST /connect/token` e recebe os tokens. A pessoa cai na tela em que estava quando o login começou.
9. **Usando o produto.** Toda chamada à API do CRM vai com `Authorization: Bearer <access_token>`. A API do CRM valida o token e usa as claims: `tenant_id` (a empresa), `cargo`, `unidades` ([token.md](../contratos/token.md)). O token vale 10 min e é renovado só com atividade ([07](07-renovacao-do-token-e-sessao.md)).

### Depois do login: o que acontece em cada situação

| Situação | O que acontece | Pede senha de novo? |
|---|---|---|
| Logou no CRM e agora abre o **Bot** (ou a "Minha empresa") | O Bot faz o authorize; o Backoffice vê a sessão e devolve o `code` direto, **sem tela**. Pede código por e-mail? Não: o código é por login, não por produto | Não |
| Recarrega a página do produto (F5) | O produto usa o `refresh_token` do `sessionStorage` para pegar um access token novo | Não |
| Usa o produto o dia todo | Renova o token a cada ~10 min **enquanto houver clique, tecla ou navegação** ([07](07-renovacao-do-token-e-sessao.md)) | Não, até o máximo do turno (12 h desde o login) |
| Fica parado | Colaborador: depois de **2 h** sem atividade; Administrador, Gerente e Staff: depois de **30 min**. A renovação volta `invalid_grant` e o produto mostra "Sua sessão expirou por inatividade" → **Entrar de novo** (passo 1) | Sim |
| Passou o máximo do turno (12 h desde o login) | Mesmo que esteja usando, a renovação é recusada → passo 1 | Sim |
| Fechou o navegador e abriu no dia seguinte | O cookie `tarsys.sessao` não tem prazo (some ao fechar o navegador) e o `refresh_token` fica no `sessionStorage` (some também). Recomeça do passo 1 | Sim (e o código do e-mail, se o cargo exigir) |
| Clicou **Sair** no produto | `GET /connect/logout` encerra a sessão do login e revoga a renovação de **todos** os produtos abertos nela; nos outros produtos, a pessoa cai no próximo refresh (no máximo ~10 min) ([08](08-sair.md)) | Sim |
| O gestor desativou o acesso, mudou cargo, unidades ou produtos, ou gerou senha provisória | O Backoffice revoga as sessões e avisa os produtos (`AcessoRevogado`); a API do produto passa a responder 401 e a renovação dá `invalid_grant` → "Sua sessão foi encerrada" | Sim |

Os tempos (30 min, 2 h, 12 h, 10 min) são parâmetros por empresa, alteráveis pelo staff sem mudar código: o front **nunca fixa** esses números, só reage a `expires_in` e `invalid_grant`.

### Trocar de produto (cliente com mais de um produto)

Não existe tela de "escolher produto" no login, e o token de um produto **não serve** no outro (o `aud` do token do CRM é `CRM`; a API do Bot recusa). Cada produto tem o **seu** endereço, o **seu** `client_id` e os **seus** tokens. O que é compartilhado é a **sessão do login** em `login.tarsys.com.br`.

Por isso trocar de produto é só **abrir o endereço do outro produto** (link no menu do produto, favorito, ou a página "Você entrou"):

1. No CRM, a pessoa clica em **Bot** (um link comum para `https://bot.tarsys.com.br`, de preferência em nova aba).
2. O front do Bot não tem token dele: faz o fluxo 01 (`/connect/authorize?client_id=bot-web...`).
3. O Backoffice vê a sessão do login, confere se o Bot está liberado para o acesso e devolve o `code` **na hora, sem tela, sem senha e sem código do e-mail**.
4. O Bot troca o código pelos tokens dele. O CRM continua aberto, com os tokens dele.

```mermaid
sequenceDiagram
    actor P as Pessoa
    participant CRM as Front do CRM
    participant BOT as Front do Bot
    participant BO as Backoffice (login.tarsys.com.br)
    Note over CRM: já logado (tokens do crm-web)
    P->>CRM: clica no link "Bot"
    CRM->>BOT: abre https://bot.tarsys.com.br
    BOT->>BO: GET /connect/authorize?client_id=bot-web&...
    BO->>BO: cookie tarsys.sessao válido + Bot liberado
    BO-->>BOT: 302 /callback?code=...  (nenhuma tela)
    BOT->>BO: POST /connect/token
    BO-->>BOT: tokens do bot-web (aud TARSYSBOT)
```

- **Quais links mostrar?** O front não tem como perguntar ao Backoffice quais produtos a pessoa tem; mostre os links dos produtos e deixe o próprio produto tratar `access_denied` ("Você não tem acesso a este produto"). **[Lucas, 06/12]**
- **A empresa não muda** ao trocar de produto: um acesso pertence a uma empresa só, e o `tenant_id` é o mesmo nos dois tokens.
- **Sair** em qualquer produto encerra a sessão do login: todos os produtos abertos caem no próximo refresh ([08](08-sair.md)).

### E o staff da Tarsys?

O staff faz **exatamente o mesmo login**, com duas diferenças:

1. **O painel do staff é um produto como os outros.** O staff abre o endereço do painel (cliente `backoffice-web`; endereço ainda **a definir**, [00 §7](00-referencia-comum.md#7-oidc-nos-fronts-dos-produtos)). O painel faz o fluxo 01, cai na tela de login geral, o staff digita **código da empresa `TARSYS`**, usuário, senha e **sempre** o código do e-mail, e volta para o painel com um token `aud = BACKOFFICE`, `cargo = StaffTarsys`. Esse token chama a API administrativa (`/api/v1/empresas`, `/licencas`, `/suporte/...`). Tempos de sessão: 30 min parado, 12 h no máximo.
2. **O acesso do staff só tem o produto `BACKOFFICE`.** Se o staff abrir `crm.tarsys.com.br` direto, recebe `access_denied`: a TARSYS não é cliente do CRM e não há "CRM da Tarsys" para ver. Para entrar no CRM ou no Bot **de um cliente**, o staff usa o **modo suporte** ([15](15-modo-suporte-staff.md)):
   - no painel, escolhe a empresa, o produto e o motivo → **Abrir sessão de suporte** (vale 60 min);
   - clica **Ir para o produto**: abre o produto do cliente com `suporte_sessao_id`, que passa pelo mesmo authorize **sem tela** (a sessão do login já existe, do painel);
   - recebe um token **da empresa cliente** (`tenant_id` do cliente), como Administrador de todas as unidades, marcado com `act` (quem é o staff); o produto mostra a faixa "Modo suporte Tarsys".
   - Para ver outro cliente ou outro produto, abre outra sessão de suporte. O painel continua aberto, com o token dele.

| Quem | Abre | Resultado |
|---|---|---|
| Cliente | CRM, Bot | Entra na própria empresa, se o produto estiver liberado no acesso |
| Administrador / Gerente | "Minha empresa" (`login.tarsys.com.br/minha-empresa`) | Gestão de acessos da própria empresa ([09](09-minha-empresa-gestao-de-acessos.md)) |
| Staff | Painel do staff | Token do Backoffice (`StaffTarsys`) |
| Staff | CRM ou Bot direto | `access_denied` |
| Staff | CRM ou Bot pelo **Ir para o produto** de uma sessão de suporte | Entra na empresa do cliente, com `act`, por até 60 min |

### Sem `retorno`: a página "Você entrou"

Quando a pessoa chega em `/entrar` sem `retorno` (digitou o endereço, ou veio do **Entrar** depois de ativar o convite ou redefinir a senha), ao chegar em `Concluido` (ou no passo 1 com `autenticado: true`) o front mostra o estado `entrou`: "Você entrou como <nome> (<codigoEmpresa>)." com:

- links fixos para os produtos (**CRM**, **Bot**): cada um abre o front do produto, que faz o fluxo 01 e passa direto, sem tela, porque a sessão já existe;
- link para **Minha empresa** (`/minha-empresa`, cliente `conta-web`, [09](09-minha-empresa-gestao-de-acessos.md)): faz o mesmo fluxo 01 no próprio `login.tarsys.com.br`. Só Administrador e Gerente entram; Colaborador recebe `access_denied`;
- botão **Sair** ([08](08-sair.md)).

O front de login **não** sabe quais produtos a pessoa tem (o `GET /sessao` não diz): mostra todos os links, e o produto não liberado responde `access_denied` no próprio produto. **[Lucas, 06/12]**

### De onde vem cada endereço (ninguém "adivinha" URL)

Cada redirecionamento tem um dono. A regra: **o front de login nunca decide para onde mandar a pessoa**. Ele só segue o `retorno` que o Backoffice montou.

| # | Redirecionamento | Quem decide o endereço | De onde vem |
|---|---|---|---|
| 1 | Produto → Backoffice (`/connect/authorize`) | Front do produto | **Configuração do front do produto**, por ambiente (ex.: `VITE_OIDC_AUTHORITY=https://login.tarsys.com.br`, `VITE_OIDC_CLIENT_ID=crm-web`, `VITE_OIDC_REDIRECT_URI=https://crm.tarsys.com.br/callback`). A biblioteca OIDC lê `<authority>/.well-known/openid-configuration` e acha sozinha o `authorization_endpoint`, o `token_endpoint` e o `end_session_endpoint` |
| 2 | Backoffice → tela de login (`/entrar?retorno=...`) | Backoffice | Configuração da **API**: `Login__UrlFront` (produção `https://login.tarsys.com.br/entrar`; homologação, o endereço do front do sócio). Também `Login__UrlAtivar` e `Login__UrlRedefinirSenha`, que vão nos e-mails |
| 3 | Tela de login → Backoffice (`retorno`) | Backoffice | O `retorno` chega **pronto** na query string: é o authorize original, com `client_id`, `redirect_uri`, `state` etc. O front de login só confere que começa com `/connect/authorize?` e navega |
| 4 | Backoffice → produto (`/callback?code=...`) | Front do produto (pede) + Backoffice (confere) | O `redirect_uri` que o produto mandou no passo 1. O Backoffice só aceita se for **exatamente** um dos cadastrados para o cliente: `Oidc__Clientes__<client_id>__RedirectUris__0..n` na configuração da API. Qualquer outro é recusado (proteção contra mandar o `code` para um site falso) |
| 5 | Depois do **Sair** (`post_logout_redirect_uri`) | Front do produto (pede) + Backoffice (confere) | Mesma ideia: `Oidc__Clientes__<client_id>__PostLogoutRedirectUris__0..n` |
| 6 | Links para **outros produtos** (troca de produto e página "Você entrou") | Cada front | **Configuração de cada front** (ex.: `VITE_URL_CRM`, `VITE_URL_BOT`, `VITE_URL_MINHA_EMPRESA`). A API **não** informa esses endereços nem quais produtos a pessoa tem: o front mostra os links e o produto trata `access_denied` |
| 7 | Painel do staff → produto do cliente (modo suporte) | Backoffice | Vem **pronto** da API em `urlEntrada`, na resposta de abrir a sessão de suporte, montado com `Suporte__UrlEntrada__CRM` / `Suporte__UrlEntrada__TARSYSBOT` da configuração da API ([15](15-modo-suporte-staff.md)) |

**Em cada ambiente** (desenvolvimento, homologação, produção) os mesmos nomes recebem valores diferentes: os fronts, nas variáveis de build (`.env`), e a API, nas variáveis de ambiente (homologação: [homologacao-render.md, seção 3.1](../processo/homologacao-render.md)). Endereço novo de front = cadastrar na API (`RedirectUris`, `PostLogoutRedirectUris`, `Origens`) **e** configurar no front. Esquecer o lado da API dá `invalid_request` (redirect_uri não cadastrada) ou erro de CORS no `/connect/token`.

Os nomes `VITE_*` acima são **sugestão** para o front (exemplo com Vite); o front escolhe os nomes. Os do lado da API (`Login__*`, `Oidc__Clientes__*`, `Suporte__UrlEntrada__*`) são os reais. **[Proposta]** para os nomes do front.

### O que o front de login nunca faz

- Não pergunta "qual produto" nem "qual empresa": vêm do `retorno` e do código da empresa.
- Não chama `/connect/token` e não guarda `access_token` nem `refresh_token`.
- Não lê nem grava `tarsys.sessao` (é httpOnly): só manda `credentials: "include"`.
- Não navega para um `retorno` que não comece com `/connect/authorize?` (evita redirecionamento aberto).

## Diagrama da tela de login (só a parte do front de login)

```mermaid
sequenceDiagram
    actor P as Pessoa
    participant FL as Front de login
    participant BO as Backoffice
    FL->>BO: GET /api/v1/autenticacao/sessao
    BO-->>FL: 200 { autenticado:false, etapa:null, csrf } + cookie tarsys.csrf
    P->>FL: código da empresa, usuário, senha
    FL->>BO: POST /api/v1/autenticacao/entrar (X-CSRF-TOKEN)
    alt credenciais corretas
        BO-->>FL: 200 { etapa } + cookie tarsys.sessao
        alt etapa = Concluido
            FL->>BO: navega para retorno (/connect/authorize)
        else etapa = CodigoEmail
            Note over FL: fluxo 03
        else etapa = TrocarSenha
            Note over FL: fluxo 05
        end
    else qualquer recusa
        BO-->>FL: 401 CREDENCIAIS_INVALIDAS (mesmo tempo de resposta)
    end
```

## Estados da tela

| Estado | O que aparece |
|---|---|
| `carregando` | Indicador enquanto chama `GET /sessao` |
| `formulario` | Campos **Código da empresa**, **Usuário**, **Senha** (com mostrar/ocultar), botão **Entrar**, link **Esqueci a senha** |
| `enviando` | Botão desabilitado com indicador; campos travados |
| `erro-credenciais` | Mensagem genérica acima do formulário; senha limpa; foco na senha; código e usuário mantidos |
| `bloqueado-tempo` | Botão desabilitado com contagem do `Retry-After` |
| `entrou` | Sem `retorno`: "Você entrou como <nome>." com links para os produtos, "Minha empresa" e **Sair** (passo a passo) |
| `erro` | Mensagem de 500 / rede com **Tentar de novo** |

Sugestão: lembrar o **código da empresa** neste navegador (em `localStorage`, só o código, nunca usuário ou senha) para não digitar toda vez. **[Proposta]**

## Passo a passo (detalhe técnico da tela)

1. Ao abrir `/entrar`, chamar `GET /api/v1/autenticacao/sessao`.
   - `autenticado: true` e `etapa: null` → já está logado: navegar para o `retorno`.
   - `etapa` = `CodigoEmail` ou `TrocarSenha` → ir direto para a tela da etapa (fluxo 03 ou 05).
   - Senão → estado `formulario`.
2. Validar os campos na tela (formatos abaixo) antes de enviar.
3. `POST /api/v1/autenticacao/entrar`. Conforme `etapa`: `Concluido` → navegar para `retorno`; `CodigoEmail` → fluxo 03; `TrocarSenha` → fluxo 05.
4. Recarregar a página em qualquer etapa repete o passo 1.

**Sem `retorno`:** estado `entrou` ([ver acima](#sem-retorno-a-página-você-entrou)).
- O `retorno` só é usado se começar com `/connect/authorize?` (fluxo 01, passo 3); qualquer outro valor é tratado como "sem `retorno`".

## Endpoints

### `GET https://login.tarsys.com.br/api/v1/autenticacao/sessao` **[Definido na 003]**

Headers: `Accept: application/json`; `credentials: "include"`. Sem CSRF.

Resposta 200:

| Campo | Tipo | Sempre | Descrição |
|---|---|---|---|
| `autenticado` | boolean | sim | `true` só com sessão completa |
| `etapa` | `"CodigoEmail"` \| `"TrocarSenha"` \| `null` | sim | Etapa que falta na sessão parcial; `null` se não há sessão ou está completa |
| `nome` | string \| null | sim | Nome da pessoa, com sessão (parcial ou completa) |
| `usuario` | string \| null | sim | Usuário do acesso, com sessão |
| `codigoEmpresa` | string \| null | sim | Código da empresa (maiúsculas), com sessão |
| `emailMascarado` | string \| null | sim | Ex.: `j•••@exemplo.com.br`, só na etapa `CodigoEmail` |
| `regrasSenha` | `{ tamanhoMinimo: int, tamanhoMaximo: int }` \| null | sim | Regras de senha da empresa, com sessão (usado na troca de senha, fluxo 05). Sem sessão, `null` |
| `csrf` | string | sim | Token para o header `X-CSRF-TOKEN` |

```json
{ "autenticado": false, "etapa": null, "nome": null, "usuario": null, "codigoEmpresa": null, "emailMascarado": null, "regrasSenha": null, "csrf": "CfDJ8Jx2..." }
```

**CSRF:** o mesmo `csrf` serve para todas as chamadas da tela, inclusive depois do `entrar`; não precisa buscar de novo a cada `POST`. Ele vale junto com o cookie `tarsys.csrf` do mesmo navegador. Se algum `POST` responder 400 com `errors.csrf` (cookie apagado, outra aba, outro navegador), chamar `GET /sessao` de novo e repetir **uma** vez.

### `POST https://login.tarsys.com.br/api/v1/autenticacao/entrar` **[Definido]**

Headers: `Content-Type: application/json`, `X-CSRF-TOKEN: <csrf>`; `credentials: "include"`.

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `codigoEmpresa` | string | sim | 3 a 20 letras e dígitos (`^[A-Za-z0-9]{3,20}$`); maiúsculas e minúsculas são iguais | `"exemplo"` |
| `usuario` | string | sim | 3 a 30 caracteres: minúsculas, dígitos, `.`, `-`, `_` (`^[a-z0-9._-]{3,30}$`); a tela converte para minúsculas antes de enviar | `"joana"` |
| `senha` | string | sim | 1 a 128 caracteres (na tela, só "obrigatório": a regra de força vale para criar senha, não para entrar) | `"••••••••"` |

Validações de formato: **[Definido na 003]** (visão §7.1). Fora do formato → 400 `VALIDACAO` com o campo em `errors` (isso não revela se o acesso existe).

```http
POST /api/v1/autenticacao/entrar
Content-Type: application/json
X-CSRF-TOKEN: CfDJ8Jx2...

{ "codigoEmpresa": "exemplo", "usuario": "joana", "senha": "minha senha" }
```

Resposta 200 + `Set-Cookie: tarsys.sessao=...; HttpOnly; Secure; SameSite=Lax; Path=/`:

| Campo | Tipo | Valores |
|---|---|---|
| `etapa` | string | `"Concluido"`, `"CodigoEmail"`, `"TrocarSenha"` |
| `emailMascarado` | string \| null | Só na etapa `CodigoEmail`: para onde foi o código (ex.: `j•••@exemplo.com.br`) |
| `reenvioEmSegundos` | int \| null | Só na etapa `CodigoEmail`: segundos até liberar o **Reenviar** (60) |

```json
{ "etapa": "CodigoEmail", "emailMascarado": "j•••@exemplo.com.br", "reenvioEmSegundos": 60 }
```

```json
{ "etapa": "Concluido", "emailMascarado": null, "reenvioEmSegundos": null }
```

## Erros e o que a tela faz

| `code` | HTTP | Quando | Tela |
|---|---|---|---|
| `CREDENCIAIS_INVALIDAS` | 401 | Empresa inexistente, usuário inexistente, senha errada, acesso desativado ou bloqueado | Estado `erro-credenciais`: "Código da empresa, usuário ou senha incorretos." **Sempre esta mensagem**; nunca dizer qual campo errou |
| `VALIDACAO` | 400 | Campo vazio ou fora do formato; CSRF ausente (`errors.csrf`) | Mensagem por campo; se for `csrf`, recarregar `GET /sessao` e reenviar uma vez |
| `MUITAS_TENTATIVAS` | 429 | Limite por IP ([00 §6](00-referencia-comum.md#6-limite-de-tentativas-429)) | Estado `bloqueado-tempo` com `Retry-After` |
| `ENVIO_EMAIL_FALHOU` | 422 | Senha certa, mas o e-mail com o código (fluxo 03) não saiu: o servidor de e-mail recusou ou não respondeu | "Não conseguimos enviar o código agora. Tente de novo em instantes." Manter o formulário preenchido (menos a senha) |
| `ERRO_INTERNO` | 500 | — | "Não foi possível entrar agora. Código: <correlationId>" |

```json
{
  "type": "https://tarsys.com.br/erros/CREDENCIAIS_INVALIDAS",
  "title": "Credenciais inválidas",
  "status": 401,
  "instance": "/api/v1/autenticacao/entrar",
  "code": "CREDENCIAIS_INVALIDAS",
  "correlationId": "req-91bc"
}
```

- Depois de `auth.bloqueio.tentativas` (5) erros seguidos, a pessoa fica bloqueada por `auth.bloqueio.minutos` (15). A resposta **continua** `CREDENCIAIS_INVALIDAS` (a tela não sabe do bloqueio, de propósito), e quem tem e-mail recebe um aviso. **[Definido]**
- Texto de ajuda abaixo do formulário: "Esqueceu a senha? Se você não tem e-mail cadastrado, peça uma nova senha ao seu gerente." **[Proposta]**

## Sessão e tempos

| Item | Valor |
|---|---|
| Sessão parcial (falta etapa) | Não serve para o authorize (volta para o front de login). Validade: a do código do e-mail (10 min) **[Spec 003, fases 4 e 7]** |
| Sessão completa | Ocioso e máximo do cargo (fluxo 07) |
| Bloqueio por erros seguidos | `auth.bloqueio.tentativas` = 5, `auth.bloqueio.minutos` = 15 |

## Situação

**Definido e implementado na 003** (fase 3): `GET /sessao`, `entrar` com CSRF, cookie `tarsys.sessao` (`HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`, sem prazo: some ao fechar o navegador; quem manda é a sessão no servidor) e `CREDENCIAIS_INVALIDAS` para qualquer recusa. Fase 8: bloqueio por erros seguidos (a senha é conferida mesmo bloqueada, para o tempo de resposta não denunciar o bloqueio; o aviso por e-mail tem o assunto "Seu acesso Tarsys foi bloqueado por alguns minutos"), limite por IP (429 com `Retry-After`) e tempo de resposta igual para todas as recusas, medido em teste.

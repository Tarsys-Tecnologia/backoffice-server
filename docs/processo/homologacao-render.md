# Homologação no Render (Staging)

Decisão: [ADR-0013](../adr/0013-homologacao-no-render.md). Detalhes técnicos: [research R9 e R10 da spec 002](../../specs/002-cadastro-minimo-staff/research.md). Verificação depois do deploy: [quickstart da 002, seção Homologação](../../specs/002-cadastro-minimo-staff/quickstart.md#homologação-us6), para o login (003), o [quickstart da 003](../../specs/003-login-unico/quickstart.md), e para o contrato com os produtos (004), o [quickstart da 004](../../specs/004-contrato-com-produtos/quickstart.md).

> **Situação (22/12/2026):** o serviço `backoffice-homologacao` foi removido. Só existe o `backoffice-server`, no workspace "Backoffice Tarsys" do Render, e este passo a passo vale para ele. Onde o texto diz "homologação" e `backoffice-homologacao.onrender.com`, leia esse serviço e o endereço dele. Ele só declara o cliente `backoffice-web`, que não usa `Produto`; as variáveis `Oidc__Clientes__<id>__Produto` passam a valer quando os clientes `crm-*`/`bot-*` (ou de um produto novo) forem configurados.

A API de homologação roda a imagem do `Dockerfile` da raiz com `ASPNETCORE_ENVIRONMENT=Staging`. Nada de segredo vai para o repositório: tudo o que é sensível fica nas variáveis de ambiente do Render.

## O que já está pronto no repositório

- `Dockerfile` multi-estágio (SDK 10 para publicar, ASP.NET 10 para rodar, usuário não root `app`) e `.dockerignore`.
- `appsettings.Staging.json`: aplica as migrações ao subir. As chaves do Data Protection ficam no banco (`comum."ChaveDataProtection"`, spec 003) e, a partir da 003, Staging **não sobe** sem os certificados do OIDC e o da Data Protection (seção 3.1).
- CORS só para as origens em `Cors:Origens`.
- Testado localmente: imagem em Staging contra Postgres, `/health/ready` 200, API do staff 401 sem a chave, CORS liberado só para a origem configurada.
- Testado localmente na 003 (T080): imagem em Staging atrás de um "proxy" (rede Docker), `criar-staff` rodando no PC contra esse banco, e o cenário inteiro do quickstart da 003 (convite, código por e-mail, token validado só pelo JWKS, troca de senha, logout em todos os produtos, desativação, bloqueio, limite por IP, ocioso).

## Passo a passo no painel (workspace "Tarsys - Tecnologia")

### 1. Postgres

1. **New → Postgres**.
2. Name: `backoffice-homologacao-db`. Database: `tarsys_backoffice`. User: `backoffice`.
3. Region: a mesma que você vai usar no web service (para o Brasil, **Ohio** ou **Virginia** são as mais próximas).
4. PostgreSQL Version: a mais nova disponível. Plan: **Free**.
5. Depois de criado, abra **Connections** e anote: *Hostname* (o interno), *Port*, *Database*, *Username* e *Password*.

### 2. Chave do staff

Gere uma chave aleatória no seu computador (40+ caracteres). Passe só para o seu sócio; não mande por e-mail aberto nem cole em chat público.

```powershell
$b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)
```

### 3. Web service

1. **New → Web Service** → escolha o repositório `Tarsys-Tecnologia/backoffice-server` (se não aparecer, conecte o GitHub ao workspace e dê acesso a esse repositório).
2. Name: `backoffice-homologacao`. Language: **Docker**. Branch: a combinada (recomendado: `main`). Region: a mesma do Postgres. Instance type: **Free**.
3. **Health Check Path**: `/health/ready`.
4. **Environment Variables**. Cada linha da tabela é **uma** variável, com o nome exatamente como está (os `__` separam níveis; não digite `*` nem junte várias numa só). **Não use o botão "Generate" do Render** para os valores: ele cria um texto aleatório no lugar do valor certo (connection string, endereços, certificados). Gere só os segredos (chave do staff, segredos de cliente e de destino) pelo comando do passo 2.

| Variável | Valor |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Staging` |
| `ASPNETCORE_HTTP_PORTS` | `10000` |
| `ConnectionStrings__Backoffice` | `Host=<hostname interno>;Port=5432;Database=tarsys_backoffice;Username=backoffice;Password=<senha>` (o Npgsql não aceita o formato `postgres://...` da "Internal Database URL"; monte assim) |
| `Staff__ChaveProvisoria` | a chave do passo 2 |
| `Cors__Origens__0` | a origem do front do seu sócio, ex.: `http://localhost:5173` (sem barra no fim). Mais origens: `Cors__Origens__1`, `Cors__Origens__2`... |
| `Proxy__RedesConfiaveis__0` / `__1` | **Obrigatória no Render**: `0.0.0.0/0` e `::/0` (spec 003, FR-028). O Render não publica a faixa do proxy dele, e o serviço só é alcançável por esse proxy. Sem ela, a API não lê o `X-Forwarded-Proto`, acha que o pedido veio em HTTP e o OIDC recusa tudo com "This server only accepts HTTPS requests" (a descoberta `/.well-known/openid-configuration` falha); e vê todo mundo com o IP do proxy, então o limite de tentativas (10 `entrar` por minuto) vale para todos juntos. Uma faixa como `10.0.0.0/8` **não** funcionou. Em produção (VPS), fixar só a faixa do proxy real |
| `AllowedHosts` | opcional em Staging; ex.: `backoffice-homologacao.onrender.com`. Em Production é obrigatório (a API não sobe com `*`) |

5. **Create Web Service**. O primeiro deploy compila a imagem (alguns minutos) e aplica as migrações ao subir. No primeiro deploy (banco vazio) o log mostra três `Failed executing DbCommand ... __EFMigrationsHistory`: é o EF procurando o histórico antes de criá-lo, esperado. A linha `libgssapi_krb5.so.2: cannot open shared object file` também é inofensiva (o Npgsql testa Kerberos, que não usamos).

### 3.1 Variáveis do login (spec 003)

Gere cada certificado no seu PC, na pasta do repositório (sai `Pfx=...` e `Senha=...`; cole cada um na variável certa e não guarde em arquivo):

```powershell
dotnet run --project src/Tarsys.Backoffice.Api -- gerar-certificado --nome assinatura
```

Rode uma vez para cada: `assinatura`, `criptografia` e `dataprotection`. **Guarde os seis valores num cofre de senhas**: o passo 5 precisa dos mesmos.

O comando sobe no perfil de desenvolvimento, que aplica as migrações antes; sem o Postgres local rodando ele para com erro de conexão. Nesse caso, desligue as migrações só para o comando (visto na T043 da 004):

```powershell
$env:Banco__AplicarMigracoesAoIniciar = "false"; dotnet run --project src/Tarsys.Backoffice.Api -- gerar-certificado --nome assinatura; Remove-Item Env:Banco__AplicarMigracoesAoIniciar
```

| Variável | Valor |
|---|---|
| `Oidc__Emissor` | o endereço público do serviço com barra no fim, ex.: `https://backoffice-homologacao.onrender.com/` |
| `Oidc__Certificados__Assinatura__0__Pfx` / `__Senha` | o certificado `assinatura` |
| `Oidc__Certificados__Criptografia__0__Pfx` / `__Senha` | o certificado `criptografia` |
| `DataProtection__Certificado__Pfx` / `__Senha` | o certificado `dataprotection`. Trocar este invalida os cookies de login e os e-mails ainda na fila |
| `Login__UrlFront` | a tela de login do front, ex.: `http://localhost:5173/entrar` |
| `Login__UrlAtivar` | a tela de primeiro acesso, ex.: `http://localhost:5173/ativar` (vai no e-mail do convite) |
| `Login__UrlRedefinirSenha` | a tela de nova senha, ex.: `http://localhost:5173/redefinir-senha` |
| `Oidc__Clientes__backoffice-web__Tipo` | `publico` |
| `Oidc__Clientes__backoffice-web__RedirectUris__0` | o callback do front do painel, ex.: `http://localhost:5173/callback` |
| `Oidc__Clientes__backoffice-web__PostLogoutRedirectUris__0` | para onde volta depois de sair, ex.: `http://localhost:5173/` |
| `Oidc__Clientes__backoffice-web__Origens__0` | a origem do front, ex.: `http://localhost:5173` |
| `Oidc__Clientes__backoffice-web__Escopos__0` | `backoffice` |
| `Oidc__Clientes__crm-web__...` e `Oidc__Clientes__bot-web__...` | iguais às do painel, com os endereços do front de cada produto e escopo `crm` / `bot`. Só quando esses fronts forem testar. Se o cliente já está configurado no ambiente, ele também precisa da variável `__Produto` (linha abaixo) |
| `Oidc__Clientes__crm-api__Tipo` / `__Segredo` / `__Escopos__0` | `confidencial` / um segredo gerado como a chave do staff / `backoffice.configuracao`. Igual para `bot-api`. Só quando o servidor do CRM ou do Bot for buscar token |
| `Oidc__Clientes__crm-web__Produto`=`CRM`, `Oidc__Clientes__crm-api__Produto`=`CRM`, `Oidc__Clientes__bot-web__Produto`=`TARSYSBOT`, `Oidc__Clientes__bot-api__Produto`=`TARSYSBOT` | **Obrigatórias para todo cliente `crm-*`/`bot-*` já configurado no ambiente, e definidas ANTES de publicar** (catálogo dinâmico): o código não tem mais esses clientes fixos, então sem `Produto` o login/token de serviço do cliente é recusado (a API sobe com um erro no log). Definir antes é seguro: o código antigo ignora a chave. `backoffice-web` e `conta-web` não levam `Produto`. O código precisa existir no catálogo e ser licenciável (`GET /api/v1/produtos`) |
| `Email__Smtp__Host` | o servidor SMTP. No Render Free: `smtp-relay.brevo.com` (abaixo) |
| `Email__Smtp__Porta` | `2525` no Render Free (Brevo). As portas 25, 465 e 587 são bloqueadas para saída no plano Free |
| `Email__Smtp__Seguranca` | `StartTls` (Brevo na 2525, ou qualquer servidor na 587); `SslNaConexao` só para a 465; `Nenhuma` nunca fora do PC |
| `Email__Smtp__Usuario` | o login SMTP (no Brevo: o "Login" da página SMTP & API, não o e-mail da conta) |
| `Email__Smtp__Senha` | a senha SMTP (no Brevo: a "SMTP key" gerada lá) |
| `Email__Remetente__Email` | o remetente, ex.: `nao-responda@tarsys.com.br`. No Brevo, precisa ser um remetente validado na conta |
| `Email__Remetente__Nome` | ex.: `Tarsys` |

**Sem SMTP não há login em homologação**: o convite e o código de verificação do staff (sempre pedido para o staff) só chegam por e-mail.

**SMTP no Render Free:** o plano Free bloqueia a saída nas portas 25, 465 e 587; com o Gmail (587/465) o log mostra `TimeoutException` ao enviar. Use um serviço que aceite outra porta: o **Brevo** (tem plano gratuito) na **2525** com `StartTls` funcionou na homologação. Em plano pago ou na VPS, qualquer SMTP na 587 serve. Diagnóstico pelo log do serviço: `E-mail ... enviado` (ok), `Falha ao enviar e-mail` com `AuthenticationException` (usuário ou senha SMTP, ou conta Brevo ainda não ativada) ou `TimeoutException` (porta bloqueada). O código do 2FA é enviado na hora: se o SMTP falhar, o `entrar` do staff responde `422 ENVIO_EMAIL_FALHOU`.

Rotação da chave de assinatura: acrescente `Oidc__Certificados__Assinatura__1__Pfx`/`__Senha` com um certificado novo; os dois aparecem no JWKS e assina o que vence por último. Depois de 10 min (validade do token), apague o `__0` e passe o novo para `__0` quando quiser.

### 3.2 Variáveis do contrato com os produtos (spec 004)

Só quando o servidor do produto tiver o receptor de webhook. Sem destino configurado a API sobe normalmente: os eventos daquele produto ficam `Pendente` (com um aviso no log a cada ciclo do worker) e saem quando o destino for configurado.

| Variável | Valor |
|---|---|
| `Outbox__Destinos__CRM__Url` | a URL do receptor de webhooks do `crm-server` em homologação |
| `Outbox__Destinos__CRM__Segredo` | o segredo HMAC combinado com o CRM (gere como a chave do staff, passo 2). O mesmo valor vai na variável do receptor no CRM |
| `Outbox__Destinos__CRM__SegredoAnterior` | só durante uma troca de segredo: o valor antigo. O Backoffice assina sempre com o atual; apague depois que o CRM deixar de aceitar o antigo |
| `Outbox__Destinos__TARSYSBOT__Url` / `__Segredo` / `__SegredoAnterior` | iguais, para o receptor do Bot |
| `Oidc__Clientes__crm-api__*` e `Oidc__Clientes__bot-api__*` | os da seção 3.1: o servidor do produto lê a configuração (`GET /api/v1/tenants/{id}/configuracao`) com esse token |

| `Suporte__UrlEntrada__TARSYSBOT` | **006:** a rota de entrada de suporte do front do Bot, com `{id}` no lugar do id da sessão, ex.: `https://bot-homologacao.exemplo/suporte?sessao={id}`. `https` obrigatório fora de Development. Sem ela a API sobe e o painel recebe `urlEntrada = null` |
| `Suporte__UrlEntrada__CRM` | igual, para o front do CRM |

Nunca aponte um destino de homologação para um receptor público (ex.: `webhook.site`) com dados reais.

**Banco:** a 004 acrescenta a migração `AdicionarModulosProduto` no schema `gestao` (tabela `Modulo` com o catálogo fixo de módulos do CRM e do Bot). Como as anteriores, ela é aplicada ao subir em Staging; o SQL idempotente revisado está em [`specs/004-contrato-com-produtos/sql/gestao.sql`](../../specs/004-contrato-com-produtos/sql/gestao.sql) (só `CREATE TABLE`, `INSERT` dos 10 módulos, `CREATE UNIQUE INDEX` e o histórico; nada destrutivo).

**Banco (006):** a migração `AdicionarSessaoSuporte` no schema `identidade` só acrescenta a tabela `SessaoSuporte`, a coluna `SessaoSuporteId` (nula) em `RegistroAutenticacao` e três índices; o `Down` desfaz tudo (testado subindo e descendo). Aplicada ao subir, como as anteriores.

**Banco (007):** a migração `AdicionarPlanos` no schema `gestao` cria `Plano`, `PlanoModulo` e `ModuloEmpresa` e acrescenta `PlanoId` (nula) e `LimitesSobrescritos` (default `{}`) em `Licenca`; nada é apagado e o `Down` desfaz. No fim do `Up`, um SQL de dados cria **um plano legado por produto e texto distinto** de plano das licenças que já existem (código derivado do texto, ex.: "Plano Básico 2" → `PLANO_BASICO_2`; todos os módulos do produto; sem limites) e liga cada licença a ele. Para o produto nada muda, só `licenca.plano` passa do texto ao código.

Depois do deploy, confira pelo Scalar com a chave do staff:
1. `GET /api/v1/planos?produto=CRM` e `?produto=TARSYSBOT`: um plano por texto antigo, `Ativo`, com todos os módulos e `limites: {}`.
2. `GET /api/v1/empresas/{id}` da empresa do piloto: cada licença com `planoId` preenchido e `limitesEfetivos: {}`.
3. Renomeie os planos legados (`PUT /api/v1/planos/{id}`, com a `versao`) se o nome não servir; o código não muda.
4. Só então ponha limites no plano (ou na licença): o produto recebe `ConfiguracaoTenantAlterada` e os acessos acima do limite ficam, mas não entram novos ([09](../front/09-minha-empresa-gestao-de-acessos.md)).

**Empresa do piloto cadastrada antes da 004:** ela não recebeu `TenantProvisionado`. Depois de configurar o destino, o staff chama `POST /api/v1/empresas/{id}/produtos/CRM/provisionar` (202). Evento que foi a `Falhou` (ex.: receptor fora do ar por mais de 7 h, ou 4xx): `GET /api/v1/outbox/falhas` e `POST /api/v1/outbox/{id}/reenviar` ([fluxo 14](../front/14-staff-entregas-com-falha.md)).

### 3.3 Variáveis da cobrança (spec 008)

Nada disso é segredo em arquivo: os valores vão só no painel do Render. Sem elas a API sobe e a cobrança fica desligada.

| Variável | Valor |
|---|---|
| `MercadoPago__AccessToken` | o Access Token da aplicação no Mercado Pago (**de teste** na homologação). Sem ele, pedir Pix responde `503 GATEWAY_INDISPONIVEL` |
| `MercadoPago__SegredoAviso` | a "assinatura secreta" dos webhooks no painel do Mercado Pago. Sem ela, todo aviso responde 401 e só a conciliação diária dá baixa |
| `MercadoPago__UrlAviso` | `https://<endereço da API>/api/v1/integracao/mercadopago/avisos`, só para registro (validada como https). **Quem manda o aviso é o painel:** cadastre essa URL nos webhooks da aplicação, tópico **Order** |
| `MercadoPago__PagadorTeste__Email` | opcional, só homologação: e-mail do usuário de teste comprador do Mercado Pago, usado como pagador |
| `Cobranca__UrlFaturas` | link da área de faturas do `conta-web` nos e-mails (opcional; sem ele o e-mail vai sem link) |
| `Cobranca__Ativa` | `false` até decidir ligar. Com `true`, o worker roda o processo diário (gerar, vencer, lembrar, suspender, conciliar) a cada `Cobranca__IntervaloMinutos` (padrão 60) |
| `Oidc__Clientes__conta-web__Escopos__1` | `backoffice.financeiro` (o `__0` continua `backoffice.acessos`): a "Minha empresa" passa a pedir faturas |

**Banco (008):** a migração `AdicionarCobranca` no schema `gestao` acrescenta `Plano.PrecoMensal` (nula) e as colunas de ciclo, isenção e motivo da suspensão em `Licenca`; cria `PrecoExtra`, `Fatura`, `ItemFatura`, `CobrancaGateway` e `PagamentoFatura`; semeia os quatro parâmetros `cobranca.*`; e marca `MotivoSuspensao = 'Staff'` nas licenças já suspensas. Nada é apagado e o `Down` desfaz. Nenhuma licença ganha ciclo na migração: planos ficam sem preço e nada é cobrado até o staff pôr preço e ativar ou **Iniciar cobrança** ([18](../front/18-staff-precos-e-extras.md)).

Ordem sugerida para ligar: (1) deploy com `Cobranca__Ativa=false`; (2) variáveis do Mercado Pago de teste e o webhook no painel; (3) preço no plano e extras, CPF/CNPJ da empresa piloto; (4) **Iniciar cobrança** na licença do piloto; (5) `Cobranca__Ativa=true`; (6) pague um Pix de teste e confira a fatura `Paga` em `GET /api/v1/faturas`.

### 4. Conferir

Rode a [verificação do quickstart](../../specs/002-cadastro-minimo-staff/quickstart.md#homologação-us6) contra `https://backoffice-homologacao.onrender.com` (ou o endereço que o Render mostrar). O contrato fica em `/openapi/v1.json`.

**Tela do Scalar** (só fora de Production, como o contrato): `/scalar/v1`. Mostra todas as rotas e permite chamar a API pelo navegador, na mesma origem da API, sem esbarrar no CORS. Para a API do staff, abra **Authentication** (ou o cadeado de uma rota), escolha `ChaveStaff` e cole a `Staff__ChaveProvisoria`: a tela manda o header `X-Chave-Staff` em cada chamada. A chave fica só no navegador; não use em computador compartilhado. As rotas de login (`/api/v1/autenticacao/*`) também podem ser chamadas por aqui, com o CSRF: ver a seção 6.

### 5. Primeiro staff, sem Shell

O plano gratuito do Render não tem Shell nem job avulso. O `criar-staff` roda no seu PC, com a mesma imagem de configuração do serviço, gravando direto no banco do Render. O e-mail do convite entra na fila do banco e **quem envia é o serviço no Render** (por isso o SMTP do passo 3.1 precisa estar configurado lá).

1. No painel do Postgres, em **Connections**, copie a **External Database URL** (`postgresql://USUARIO:SENHA@HOST/BANCO`). Em **Access Control**, confira que o IP do seu PC pode conectar (o padrão libera todos).
2. Abra um PowerShell **novo** na pasta do repositório (as variáveis ficam só nesta janela; feche-a no fim) e preencha com as partes da URL e os **mesmos** valores do serviço:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Staging"
$env:Banco__AplicarMigracoesAoIniciar = "false"
$env:ConnectionStrings__Backoffice = "Host=HOST;Port=5432;Database=BANCO;Username=USUARIO;Password=SENHA;SSL Mode=Require"
$env:Oidc__Emissor = "https://backoffice-homologacao.onrender.com/"
$env:Login__UrlAtivar = "http://localhost:5173/ativar"
$env:Oidc__Certificados__Assinatura__0__Pfx = "..."
$env:Oidc__Certificados__Assinatura__0__Senha = "..."
$env:Oidc__Certificados__Criptografia__0__Pfx = "..."
$env:Oidc__Certificados__Criptografia__0__Senha = "..."
$env:DataProtection__Certificado__Pfx = "..."
$env:DataProtection__Certificado__Senha = "..."
dotnet run --project src/Tarsys.Backoffice.Api --no-launch-profile -- criar-staff --nome "Seu Nome" --usuario seuusuario --email seu@email.com
```

3. Esperado: `Staff criado (Pendente). Convite enviado para ...`. Em até alguns segundos (com o serviço acordado) o e-mail chega; o link abre a tela de primeiro acesso do front, com o código da empresa `TARSYS`.
4. Rodar de novo com um staff **ativo** é recusado (`CONFLITO`). Enquanto o primeiro estiver pendente, rodar de novo cria outro staff pendente: não repita sem necessidade. Os demais staff são criados pela API do staff, já logado.

Por que cada detalhe:
- `--no-launch-profile`: sem ele o `dotnet run` usa o perfil de desenvolvimento e ignora o `ASPNETCORE_ENVIRONMENT`.
- `Banco__AplicarMigracoesAoIniciar=false`: quem migra é o serviço no deploy; o PC só grava o staff.
- `DataProtection__Certificado` igual ao do serviço: o e-mail na fila é cifrado com as chaves do banco, protegidas por esse certificado. Com outro, o serviço não consegue ler o convite.
- `Login__UrlAtivar` igual ao do serviço: o link do e-mail é montado no seu PC.

Testado localmente (T080) com um Postgres exposto como o do Render e a imagem em Staging, e usado contra o Render de verdade em 06/12 (com `SSL Mode=Require`).

### 6. Testar o login sem front

Enquanto o front de login não existe, dá para fazer o primeiro acesso e o login pela tela do Scalar (`/scalar/v1`) ou pelo PowerShell. A ordem das chamadas é a do [guia rápido do front](../front/README.md#guia-rápido-do-convite-ao-token).

**Regras para as duas ferramentas:**
- Toda rota `POST /api/v1/autenticacao/*` exige o header `X-CSRF-TOKEN` com o `csrf` do `GET /api/v1/autenticacao/sessao`, e o cookie `tarsys.csrf` que esse `GET` grava. Sem o header: `400 VALIDACAO` com `errors.csrf`.
- O mesmo `csrf` serve para a sequência inteira (não muda depois do `entrar`). Ele só é aceito com os **mesmos** cookies e o **mesmo** header de autenticação do `GET /sessao`: no Scalar, deixe a `ChaveStaff` ligada (ou desligada) do começo ao fim; no PowerShell, use a mesma `-WebSession`.
- A `ChaveStaff` não serve para estas rotas; elas não pedem chave.
- Depois de usar o Scalar com senha no corpo, limpe o histórico de requisições dele (ícone de relógio).

**Primeiro acesso pelo Scalar** (link do e-mail: `<Login__UrlAtivar>?token=<token>`):
1. `GET /api/v1/autenticacao/sessao` → copie o `csrf` da resposta.
2. `POST /api/v1/autenticacao/convite`, header `X-CSRF-TOKEN` = o `csrf`, corpo `{ "token": "<token do e-mail>" }` → 200 com código da empresa, usuário e validade.
3. `POST /api/v1/autenticacao/ativar`, mesmo header, corpo `{ "token": "<token>", "novaSenha": "<senha>" }` → 204.

**Login pelo Scalar:**
1. `GET /api/v1/autenticacao/sessao` → `csrf`.
2. `POST /api/v1/autenticacao/entrar`, header `X-CSRF-TOKEN`, corpo `{ "codigoEmpresa": "TARSYS", "usuario": "<usuario>", "senha": "<senha>" }` → `etapa: "CodigoEmail"` (staff sempre recebe o código).
3. `POST /api/v1/autenticacao/codigo`, mesmo header, corpo `{ "codigo": "<6 dígitos do e-mail>" }` → `etapa: "Concluido"`. `GET /sessao` passa a responder `autenticado: true`.

**Pelo PowerShell** (pede token e senha sem mostrar na tela; troque o endereço se for outro serviço):

```powershell
$base = "https://backoffice-server-vd01.onrender.com/api/v1/autenticacao"
$s = $null
$sessao = Invoke-RestMethod "$base/sessao" -SessionVariable s
$h = @{ "X-CSRF-TOKEN" = $sessao.csrf }
$token = Read-Host "Token do convite"
Invoke-RestMethod "$base/convite" -Method Post -WebSession $s -Headers $h -ContentType "application/json" -Body (@{ token = $token } | ConvertTo-Json)
$senha = [Net.NetworkCredential]::new("", (Read-Host "Nova senha" -AsSecureString)).Password
Invoke-WebRequest "$base/ativar" -Method Post -WebSession $s -Headers $h -ContentType "application/json" -Body (@{ token = $token; novaSenha = $senha } | ConvertTo-Json) | Select-Object StatusCode
```

Para o login, na mesma janela: `POST $base/entrar` com `@{ codigoEmpresa = "TARSYS"; usuario = "..."; senha = $senha }` e depois `POST $base/codigo` com `@{ codigo = (Read-Host "Código") }`, sempre com `-WebSession $s -Headers $h`.

**Limite: o token OIDC só sai com um front.** O `/connect/authorize` é um redirecionamento de navegador: sem sessão, ele manda para `Login__UrlFront?retorno=...`; com sessão, volta para o `redirect_uri` do cliente com `?code=`. Por isso, para pegar o token do painel (`backoffice-web`) ou de um produto é preciso um front rodando no endereço cadastrado no cliente (ou um cliente OIDC de teste que abra o navegador e escute nesse endereço). Pelo Scalar e pelo PowerShell só se testa a parte da API de autenticação. Até o painel ter login, o staff opera a homologação pela `ChaveStaff` (seção 4). A área "Minha empresa" (API `/api/v1/empresa` e `/api/v1/acessos*`, fluxo 09) só aceita o token do `conta-web`: sem o front dela, ela é provada pelos testes automáticos ([quickstart da 005](../../specs/005-gestao-de-acessos-minha-empresa/quickstart.md)).

**Clientes OIDC na homologação** (variáveis da seção 3.1; o front de quem desenvolve roda, por exemplo, em `http://localhost:5173`):

| `client_id` | `scope` | `RedirectUris__0` | `PostLogoutRedirectUris__0` | `Origens__0` |
|---|---|---|---|---|
| `backoffice-web` (painel) | `openid backoffice offline_access` | `http://localhost:5173/callback` | `http://localhost:5173/` | `http://localhost:5173` |
| `conta-web` ("Minha empresa", 005; `Escopos__0 = backoffice.acessos`) | `openid backoffice.acessos offline_access` | `http://localhost:5173/minha-empresa/callback` | `http://localhost:5173/` | `http://localhost:5173` |
| `crm-web` / `bot-web` | `openid crm offline_access` / `openid bot offline_access` | o callback do front do produto | a inicial do front do produto | a origem do front do produto |

O `redirect_uri` do authorize e o `post_logout_redirect_uri` do logout precisam ser **exatamente** os cadastrados. A origem do front também precisa estar em `Cors__Origens__*` (para `/api/v1/autenticacao/*`, seção 3) e em `Origens__*` do cliente (para `/connect/token`). Os cookies saem com `SameSite=None` só em Staging; se o navegador bloquear cookie de terceiros, use o proxy do servidor de desenvolvimento ([00 §2.2](../front/00-referencia-comum.md)).

## Limites do plano gratuito

- O serviço dorme depois de ~15 min sem uso; a primeira chamada leva de 30 s a 1 min.
- O Postgres gratuito expira depois de um período (o Render avisa por e-mail). Para recriar: crie outro, troque `ConnectionStrings__Backoffice` e faça novo deploy; as migrações recriam tudo. Só há dado de teste.
- Sem SMTP (`Email__Smtp__Host`), a fila de e-mail fica pendente e ninguém consegue entrar (convite e código vão por e-mail).
- Saída SMTP bloqueada nas portas 25, 465 e 587: use o Brevo na 2525 (seção 3.1).
- O serviço dormindo também segura a fila: o e-mail sai quando ele acorda.

## Trocar a chave do staff

Gere outra (passo 2), troque `Staff__ChaveProvisoria` no painel e salve: o Render reinicia o serviço. A chave antiga para de valer na hora.

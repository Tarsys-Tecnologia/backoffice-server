# Homologação no Render (Staging)

Decisão: [ADR-0013](../adr/0013-homologacao-no-render.md). Detalhes técnicos: [research R9 e R10 da spec 002](../../specs/002-cadastro-minimo-staff/research.md). Verificação depois do deploy: [quickstart da 002, seção Homologação](../../specs/002-cadastro-minimo-staff/quickstart.md#homologação-us6), para o login (003), o [quickstart da 003](../../specs/003-login-unico/quickstart.md), e para o contrato com os produtos (004), o [quickstart da 004](../../specs/004-contrato-com-produtos/quickstart.md).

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
4. **Environment Variables**:

| Variável | Valor |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Staging` |
| `ASPNETCORE_HTTP_PORTS` | `10000` |
| `ConnectionStrings__Backoffice` | `Host=<hostname interno>;Port=5432;Database=tarsys_backoffice;Username=backoffice;Password=<senha>` (o Npgsql não aceita o formato `postgres://...` da "Internal Database URL"; monte assim) |
| `Staff__ChaveProvisoria` | a chave do passo 2 |
| `Cors__Origens__0` | a origem do front do seu sócio, ex.: `http://localhost:5173` (sem barra no fim). Mais origens: `Cors__Origens__1`, `Cors__Origens__2`... |
| `Proxy__RedesConfiaveis__0` | a rede de onde o proxy do Render chama o serviço, em CIDR (spec 003, FR-028). **Confirme o valor com o suporte ou a documentação do Render antes de usar.** Sem ela, a API ignora o `X-Forwarded-For` e vê todo mundo com o IP do proxy: o limite de tentativas (10 `entrar` por minuto) passa a valer para todos os usuários juntos |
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
| `Oidc__Clientes__crm-web__...` e `Oidc__Clientes__bot-web__...` | iguais às do painel, com os endereços do front de cada produto e escopo `crm` / `bot`. Só quando esses fronts forem testar |
| `Oidc__Clientes__crm-api__Tipo` / `__Segredo` / `__Escopos__0` | `confidencial` / um segredo gerado como a chave do staff / `backoffice.configuracao`. Igual para `bot-api`. Só quando o servidor do CRM ou do Bot for buscar token |
| `Email__Smtp__Host`, `__Porta`, `__Seguranca`, `__Usuario`, `__Senha` | o SMTP (Gmail ou Brevo). `Seguranca`: `StartTls` (porta 587) ou `SslNaConexao` (465) |
| `Email__Remetente__Email` / `__Nome` | o remetente, ex.: `nao-responda@tarsys.com.br` / `Tarsys` |

**Sem SMTP não há login em homologação**: o convite e o código de verificação do staff (sempre pedido para o staff) só chegam por e-mail.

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

Nunca aponte um destino de homologação para um receptor público (ex.: `webhook.site`) com dados reais.

**Banco:** a 004 acrescenta a migração `AdicionarModulosProduto` no schema `gestao` (tabela `Modulo` com o catálogo fixo de módulos do CRM e do Bot). Como as anteriores, ela é aplicada ao subir em Staging; o SQL idempotente revisado está em [`specs/004-contrato-com-produtos/sql/gestao.sql`](../../specs/004-contrato-com-produtos/sql/gestao.sql) (só `CREATE TABLE`, `INSERT` dos 10 módulos, `CREATE UNIQUE INDEX` e o histórico; nada destrutivo).

**Empresa do piloto cadastrada antes da 004:** ela não recebeu `TenantProvisionado`. Depois de configurar o destino, o staff chama `POST /api/v1/empresas/{id}/produtos/CRM/provisionar` (202). Evento que foi a `Falhou` (ex.: receptor fora do ar por mais de 7 h, ou 4xx): `GET /api/v1/outbox/falhas` e `POST /api/v1/outbox/{id}/reenviar` ([fluxo 14](../front/14-staff-entregas-com-falha.md)).

### 4. Conferir

Rode a [verificação do quickstart](../../specs/002-cadastro-minimo-staff/quickstart.md#homologação-us6) contra `https://backoffice-homologacao.onrender.com` (ou o endereço que o Render mostrar). O contrato fica em `/openapi/v1.json`.

**Tela do Scalar** (só fora de Production, como o contrato): `/scalar/v1`. Mostra todas as rotas e permite chamar a API pelo navegador, na mesma origem da API, sem esbarrar no CORS. Para a API do staff, abra **Authentication** (ou o cadeado de uma rota), escolha `ChaveStaff` e cole a `Staff__ChaveProvisoria`: a tela manda o header `X-Chave-Staff` em cada chamada. A chave fica só no navegador; não use em computador compartilhado. As rotas de login (`/api/v1/autenticacao/*`) pedem cookie e CSRF e são testadas pelo front, não por aqui.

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

Testado localmente (T080) com um Postgres exposto como o do Render e a imagem em Staging. Não testado contra o Render de verdade: se a conexão recusar o SSL, mande a mensagem de erro.

## Limites do plano gratuito

- O serviço dorme depois de ~15 min sem uso; a primeira chamada leva de 30 s a 1 min.
- O Postgres gratuito expira depois de um período (o Render avisa por e-mail). Para recriar: crie outro, troque `ConnectionStrings__Backoffice` e faça novo deploy; as migrações recriam tudo. Só há dado de teste.
- Sem SMTP (`Email__Smtp__Host`), a fila de e-mail fica pendente e ninguém consegue entrar (convite e código vão por e-mail).
- O serviço dormindo também segura a fila: o e-mail sai quando ele acorda.

## Trocar a chave do staff

Gere outra (passo 2), troque `Staff__ChaveProvisoria` no painel e salve: o Render reinicia o serviço. A chave antiga para de valer na hora.

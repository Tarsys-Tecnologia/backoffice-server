# Homologação no Render (Staging)

Decisão: [ADR-0013](../adr/0013-homologacao-no-render.md). Detalhes técnicos: [research R9 e R10 da spec 002](../../specs/002-cadastro-minimo-staff/research.md). Verificação depois do deploy: [quickstart da 002, seção Homologação](../../specs/002-cadastro-minimo-staff/quickstart.md#homologação-us6).

A API de homologação roda a imagem do `Dockerfile` da raiz com `ASPNETCORE_ENVIRONMENT=Staging`. Nada de segredo vai para o repositório: tudo o que é sensível fica nas variáveis de ambiente do Render.

## O que já está pronto no repositório

- `Dockerfile` multi-estágio (SDK 10 para publicar, ASP.NET 10 para rodar, usuário não root `app`) e `.dockerignore`.
- `appsettings.Staging.json`: aplica as migrações ao subir. As chaves do Data Protection ficam no banco (`comum."ChaveDataProtection"`, spec 003) e, a partir da 003, Staging exige os secrets `DataProtection__Certificado__Pfx`/`__Senha` e os certificados do OIDC (ver o quickstart da 003, seção Homologação).
- CORS só para as origens em `Cors:Origens`.
- Testado localmente: imagem em Staging contra Postgres, `/health/ready` 200, API do staff 401 sem a chave, CORS liberado só para a origem configurada.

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

5. **Create Web Service**. O primeiro deploy compila a imagem (alguns minutos) e aplica as migrações ao subir.

### 4. Conferir

Rode a [verificação do quickstart](../../specs/002-cadastro-minimo-staff/quickstart.md#homologação-us6) contra `https://backoffice-homologacao.onrender.com` (ou o endereço que o Render mostrar). O contrato fica em `/openapi/v1.json`.

## Limites do plano gratuito

- O serviço dorme depois de ~15 min sem uso; a primeira chamada leva de 30 s a 1 min.
- O Postgres gratuito expira depois de um período (o Render avisa por e-mail). Para recriar: crie outro, troque `ConnectionStrings__Backoffice` e faça novo deploy; as migrações recriam tudo. Só há dado de teste.
- Sem e-mail em homologação (sem `Email__Smtp__Host`): a fila fica pendente.

## Trocar a chave do staff

Gere outra (passo 2), troque `Staff__ChaveProvisoria` no painel e salve: o Render reinicia o serviço. A chave antiga para de valer na hora.

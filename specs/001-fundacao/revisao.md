# Revisão da feature 001 — Fundação

Registro das verificações de qualidade (gates G3–G6, ADR-0011 do CRM via ADR-0012). Atualizado a cada fase.

## T065 — A CI barra o que deve barrar (SC-005)

Os passos da CI (`.github/workflows/ci.yml`) foram executados localmente com uma violação de cada vez, e cada violação foi removida em seguida. A execução no GitHub Actions acontece no primeiro PR da branch `001-fundacao` (o workflow roda em `pull_request` e em push na `main`).

| Violação introduzida de propósito | Passo da CI | Resultado |
|---|---|---|
| Variável não usada em `Domain/Abstractions` | `dotnet build -warnaserror` | Falhou: `error CS0219` (aviso tratado como erro) |
| Teste com `Assert.Fail` em `UnitTests` | `dotnet test` | Falhou: `falhou: 1` |
| Classe de `Persistence.Identidade` usando `GestaoDbContext` | `dotnet test` (ArchitectureTests) | Falhou: `FronteiraModulosTests` (registrado na T006) |
| Arquivo fora do `.editorconfig` (fim de linha CRLF) | `dotnet format --verify-no-changes` | Falhou: `ENDOFLINE` (visto na Fase 1) |
| Pacote com vulnerabilidade conhecida | `dotnet restore` (`NuGetAudit` com nível `low`) | Coberto pelo `Directory.Build.props`; não simulado |

Pendente: confirmar no GitHub Actions quando o PR da `001-fundacao` for aberto.

## Provas de "teste falha pelo motivo certo" (resumo)

Detalhe sob cada task no [tasks.md](tasks.md).

| Fase | Prova |
|---|---|
| Base comum | Fronteira de módulos pega violação proposital |
| US1 | Sem interceptor → sem auditoria; sem `ReadFrom.Services` → sem log da exceção |
| US2 | Sem `FOR UPDATE SKIP LOCKED` → eventos entregues em dobro |
| US4 | Cifra trocada por texto puro → conteúdo legível no banco |
| US5 | Antes da implementação: `/health`, `/health/ready` e `/openapi/v1.json` → 404 |

## T070 — SQL das migrações (Art. VIII)

Scripts idempotentes gerados com `dotnet ef migrations script --idempotent`, um por contexto, em [`sql/`](sql/):
[`comum.sql`](sql/comum.sql), [`gestao.sql`](sql/gestao.sql), [`identidade.sql`](sql/identidade.sql).

Revisado: só `CREATE SCHEMA`, `CREATE TABLE`, `CREATE INDEX` (incluindo o índice parcial da fila), uma FK dentro do schema
`gestao` (`ParametroValor` → `ParametroDefinicao`) e `INSERT` do seed dos 12 `auth.*`. Nenhum `DROP`, `RENAME` ou `ALTER`
destrutivo; nenhuma FK entre schemas (Art. III). Cada contexto tem o histórico de migração no próprio schema.

## T071 — Revisão final com checklist de segurança (Art. XI)

| Item | Situação |
|---|---|
| Segredos fora do repositório | OK. `appsettings*.json` sem segredo; `.env` ignorado (só `.env.example` versionado); connection string em User Secrets; segredo HMAC e senha SMTP só por configuração/secret |
| Nada sensível em log | OK, com teste (SC-006): corpo de e-mail, senha SMTP e segredo HMAC não aparecem. **Corrigido nesta revisão:** os logs de diagnóstico do ASP.NET Core (que incluem caminho e query string) foram rebaixados para `Warning` no Serilog; o log de request próprio registra só o caminho, sem query |
| Erro 500 sem detalhe interno | OK, com teste (sem stack trace, sem mensagem da exceção, sem `detail`) |
| Auditoria por interceptor, sem campos sensíveis | OK, com teste (`.Sensivel()`) |
| Conteúdo de e-mail da fila cifrado | OK, com teste (Data Protection) |
| Correlação não permite injeção em log | OK: `X-Correlation-Id` só aceita `[A-Za-z0-9._-]{1,64}`, senão é gerado |
| OpenAPI e detalhes de saúde fora de produção | OK, com teste |
| `UltimoErro` da outbox sem conteúdo | OK: guarda só status HTTP / tipo do erro |

Pendências levadas para frente (não bloqueiam a 001):

1. **Token em caminho de URL (spec 003).** O `docs/front/04` propõe `GET /api/v1/autenticacao/convites/{token}`. O caminho entra no log de request; trocar por `POST` com o token no corpo, ou mascarar o caminho no log, ao fechar a 003.
2. **Chaves do Data Protection em produção (deploy).** Hoje ficam em arquivo no diretório configurado; em produção, volume persistido e cifradas com certificado (`ProtectKeysWithCertificate`), como na visão §11.
3. **Proxy (deploy/003).** Sem `UseHttpsRedirection`/HSTS porque o TLS termina no proxy; configurar `ForwardedHeaders` e restringir `AllowedHosts` quando houver o proxy.
4. **Rate limiting (003).** Não há endpoint de autenticação na 001.

## T072 — Cenários do quickstart (rodados em 2026-12-01)

Com `docker compose up -d`, connection string em User Secrets e `dotnet run --launch-profile https`:

| # | Cenário | Resultado |
|---|---|---|
| 1 | `GET /health` com `X-Correlation-Id: teste-123` | 200 `{"status":"Healthy",...}`, header devolvido igual |
| 2 | `GET /health/ready` | 200, verificação `banco` Healthy |
| 2b | Banco parado → `/health/ready` | 503 `Unhealthy`; `/health` continua 200; banco de volta → 200 |
| 3 | Seed em `gestao."ParametroDefinicao"` | 12 linhas, padrões entre 8 e 120 |
| 4 | `GET /openapi/v1.json` em Development | 200 (o 404 em Production está coberto por teste) |
| 5 | Correlação | ver cenário 1 |

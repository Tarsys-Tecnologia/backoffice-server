# Quickstart: Fundação do Backoffice (001)

Guia para validar a feature de ponta a ponta. Detalhes de dados em [data-model.md](data-model.md); decisões em [research.md](research.md).

## Pré-requisitos

| Item | Versão | Observação |
|---|---|---|
| SDK do .NET | 10.0.404 (fixado no `global.json`) | Instalado na máquina do Lucas em 2026-11-26 |
| Docker | 29.x (já instalado) | Testcontainers e Compose de desenvolvimento |
| Git Bash | — | Scripts do Spec Kit |

## Subir o ambiente de desenvolvimento

```powershell
copy .env.example .env
```

```powershell
docker compose up -d
```

- PostgreSQL 18 em `localhost:5433`, banco `tarsys_backoffice` (a porta 5433 evita colisão com o PostgreSQL 18 instalado na máquina).
- Mailpit: SMTP em `localhost:1025`, caixa de entrada em http://localhost:8025.

Connection string de desenvolvimento em User Secrets (senha = `POSTGRES_PASSWORD` do `.env`):

```powershell
dotnet user-secrets set "ConnectionStrings:Backoffice" "Host=localhost;Port=5433;Database=tarsys_backoffice;Username=backoffice;Password=troque-esta-senha" --project src/Tarsys.Backoffice.Api
```

```powershell
dotnet run --project src/Tarsys.Backoffice.Api --launch-profile https
```

A API aplica as migrações em desenvolvimento ao iniciar (`Banco:AplicarMigracoesAoIniciar`) e sobe em `https://localhost:5001`.

As chaves do Data Protection (usadas para cifrar os e-mails da fila) ficam em desenvolvimento na pasta `.keys/` da raiz, configurável em `DataProtection:DiretorioChaves` e **ignorada pelo git**; em produção, num volume persistido (visão §11). Apagar essa pasta torna ilegíveis os e-mails ainda na fila.

## Cenários de validação

| # | Cenário | Como verificar | Esperado | Spec |
|---|---|---|---|---|
| 1 | Liveness | `GET https://localhost:5001/health` | 200 `{"status":"Healthy"}` | US5, FR-022 |
| 2 | Readiness com banco fora | `docker compose stop postgres`, depois `GET /health/ready` | 503 `Unhealthy`; ao subir o banco de novo, 200 | US5 |
| 3 | Parâmetros em seed | No banco: `select "Chave", "ValorPadrao" from gestao."ParametroDefinicao"` | As 12 chaves `auth.*` com os padrões da tabela do data-model | US3, FR-018 |
| 4 | OpenAPI só fora de produção | `GET /openapi/v1.json` em Development (200) e com `ASPNETCORE_ENVIRONMENT=Production` (404) | — | FR-027 |
| 5 | Correlação | `GET /health` com header `X-Correlation-Id: teste-123` | O mesmo valor volta no response | FR-004 |

Os cenários de pipeline, auditoria, outbox, webhook assinado, retentativa, trava entre workers, e-mail imediato e pela fila e limpeza são cobertos por testes automatizados (o command de exemplo existe só nos testes):

```powershell
dotnet test
```

| Teste de integração | Prova |
|---|---|
| Pipeline: command de exemplo grava dado + auditoria; inválido → 400 sem gravar; exceção → 500 com rollback | US1, SC-004 |
| Outbox: evento entregue ao receptor de teste com assinatura válida em < 10 s | US2, SC-001 |
| Outbox: receptor fora do ar → retentativas; ao voltar, entrega; 4xx → `Falhou` + log + métrica | US2, SC-002, FR-011a |
| Outbox: dois workers no mesmo banco → cada evento entregue uma vez | FR-012 |
| E-mail imediato e pela fila via Mailpit; conteúdo cifrado no banco | US4, FR-016a |
| Parâmetro: padrão, sobrescrita por empresa, fora da faixa → `PARAMETRO_FORA_DA_FAIXA` | US3, SC-003 |
| Logs dos testes sem segredo HMAC, senha SMTP ou corpo de e-mail | SC-006 |
| Arquitetura: módulo não usa persistência do outro; controller só despacha | FR-025 |

## CI

Todo PR roda `.github/workflows/ci.yml`: build com warnings como erro, `dotnet format --verify-no-changes` e `dotnet test` (com Docker). PR vermelho não entra (SC-005).

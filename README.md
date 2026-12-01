# Backoffice Tarsys — server

Serviço interno da Tarsys e fonte da verdade de duas coisas para todos os produtos (CRM, TarsysBot):
**quem é quem** (login único: pessoas, acessos, 2FA, sessões e tokens) e **o que cada empresa contratou**
(empresas, unidades, licenças, módulos e parâmetros). Só backend: as telas ficam em outro projeto.

> **Situação:** feature 001 (fundação) implementada na branch `001-fundacao`. Próxima: 002 (cadastro mínimo do staff).

## Leia primeiro

1. [Constituição](.specify/memory/constitution.md) — as regras que valem para todo PR.
2. [Visão e arquitetura](docs/produto/visao-e-arquitetura.md) e [roadmap](docs/produto/roadmap-features.md).
3. [ADRs](docs/adr/README.md), [contratos com os produtos](docs/contratos/README.md) e [fluxos para o front](docs/front/README.md).
4. Padrões e processo: os do CRM por link — [docs/padroes](docs/padroes/README.md) e [docs/processo](docs/processo/README.md).

## Stack

.NET 10 · ASP.NET Core (Controllers + CQRS, dispatcher próprio) · EF Core + PostgreSQL 18 · FluentValidation ·
Serilog · OpenTelemetry · MailKit · xUnit v3 + AwesomeAssertions + NSubstitute + Testcontainers.

## Rodar localmente

Pré-requisitos: SDK do .NET 10.0.404 (fixado no `global.json`) e Docker.

```powershell
copy .env.example .env
```

```powershell
docker compose up -d
```

```powershell
dotnet user-secrets set "ConnectionStrings:Backoffice" "Host=localhost;Port=5433;Database=tarsys_backoffice;Username=backoffice;Password=troque-esta-senha" --project src/Tarsys.Backoffice.Api
```

```powershell
dotnet run --project src/Tarsys.Backoffice.Api --launch-profile https
```

- API: https://localhost:5001 (`/health`, `/health/ready`, `/openapi/v1.json`).
- E-mails de desenvolvimento: http://localhost:8025 (Mailpit).
- Use na senha do `user-secrets` o mesmo valor de `POSTGRES_PASSWORD` do seu `.env`.
- Para a API do staff (feature 002), defina também a chave provisória: `dotnet user-secrets set "Staff:ChaveProvisoria" "<32+ caracteres aleatórios>" --project src/Tarsys.Backoffice.Api` e mande-a no header `X-Chave-Staff`.

Detalhes e cenários de validação: [quickstart da 001](specs/001-fundacao/quickstart.md).

Homologação online (Render): [docs/processo/homologacao-render.md](docs/processo/homologacao-render.md).

## Testes

```powershell
dotnet test --solution Tarsys.Backoffice.sln
```

Os testes de integração sobem PostgreSQL e Mailpit em containers (Docker precisa estar rodando).
Com cobertura: acrescente `--coverlet --coverlet-output-format cobertura`.

## Fluxo de trabalho

Toda feature passa pelo Spec Kit (`/speckit-specify` → `clarify` → `plan` → `tasks` → `analyze` → `implement`),
com teste antes do código, Conventional Commits e PR revisado pelos dois sócios. Ver [docs/processo](docs/processo/README.md).

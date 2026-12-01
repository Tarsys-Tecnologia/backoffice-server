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

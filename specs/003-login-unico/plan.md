# Implementation Plan: Login único

**Branch**: `003-login-unico` | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/003-login-unico/spec.md` (aprovada no G1 em 2026-12-02)

**Status**: Plano e tasks aprovados no G2 em 2026-12-02 (Lucas: "Tudo aprovado"): pacotes OpenIddict 7.10.0, hash do Identity sem `UserManager` (ADR-0014) e lista de senhas comuns do SecLists.

## Summary

Módulo Identidade de verdade: `Pessoa` e `Acesso` (cargo, unidades, produtos), sessão de login com etapas (código do e-mail, troca de senha), convite e senha provisória, redefinição, e um servidor OIDC (OpenIddict) em passthrough que emite JWT assinados para CRM, Bot e Backoffice, com refresh rotativo, ocioso e máximo por cargo conferidos a cada renovação e logout de todos os produtos da sessão. API de autenticação do front de login com CSRF, cookie de sessão, mensagem única, bloqueio, limite por IP e registro de autenticação. API do staff para acessos das empresas (inclui definir o administrador), login do staff no Backoffice (a chave da 002 fica fora de produção até a 005), primeiro staff por comando de linha. Chaves de assinatura e do Data Protection persistidas e protegidas. Decisões em [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10 (SDK 10.0.404).

**Primary Dependencies**: as da 001/002 + **`OpenIddict.AspNetCore` 7.10.0** (Api) e **`OpenIddict.EntityFrameworkCore` 7.10.0** (Infrastructure), ambos Apache-2.0 — **pedem aprovação do Lucas** (Art. IX, research R1). Hash de senha, cookies, antiforgery, rate limiting e CORS: framework compartilhado do ASP.NET Core, sem pacote. Lista de senhas comuns: arquivo embutido, download pede aprovação (research R6).

**Storage**: PostgreSQL, schema `identidade` (`Pessoa`, `Acesso`, `AcessoUnidade`, `AcessoProduto`, `SessaoLogin`, `CodigoVerificacao`, `TokenUsoUnico`, `RegistroAutenticacao`, tabelas do OpenIddict) e `comum."ChaveDataProtection"` — [data-model.md](data-model.md). Migrações só aditivas.

**Testing**: xUnit v3 + AwesomeAssertions + NSubstitute + Testcontainers (Postgres + Mailpit), `FakeTimeProvider` para ocioso/máximo/validades. Fluxo OIDC de ponta a ponta com PKCE e validação do token só pelo JWKS (classes do `Microsoft.IdentityModel`, transitivas do OpenIddict).

**Target Platform**: Linux (Docker). Homologação no Render (ADR-0013); produção na VPS.

**Project Type**: web-service (API + servidor OIDC).

**Performance Goals**: login abaixo de 1 s no servidor (o hash de senha domina, ~100 ms); sem meta de vazão (dezenas de pessoas no piloto).

**Constraints**: mensagem e tempo iguais em toda recusa de login; nada sensível em log, auditoria ou registro; Production sem chave do staff e sem cookie entre origens; chaves sobrevivem a deploy.

**Scale/Scope**: uma empresa no piloto; centenas de acessos no primeiro ano.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.* Resultado: **passa**, antes e depois do desenho; pacotes (Art. IX) e mudança da ADR-0002 (research R2) aprovados no G2.

- [x] **Art. I** Núcleo genérico: cargos fixos e iguais para todos; nada por cliente; tempos por parâmetro.
- [x] **Art. II** Isolamento: o token carrega só a empresa do acesso; `tenant_id` nunca vem do cliente; a API do staff é administrativa (`[AdministrativeAccess]`, auditada); o login acha o acesso por código da empresa + usuário, nunca por e-mail.
- [x] **Art. III** Dois módulos: Identidade lê a Gestao só pela `IGestaoConsulta` (R11); sem FK entre schemas; o teste de fronteira passa a permitir só essa interface.
- [x] **Art. IV** Configuração: tempos e limites de negócio são os parâmetros `auth.*` da 001; limites por IP e clientes OIDC por ambiente em configuração de operação (não regra de negócio).
- [x] **Art. V** Controllers finos + CQRS: endpoints OIDC em passthrough chamando handlers; um command/query por endpoint da API de autenticação e do staff.
- [x] **Art. VI** Test-first: tudo com teste antes, incluindo tempo de resposta, Production fechada, nada sensível em log.
- [x] **Art. VII** Contratos: [autenticacao-api](contracts/autenticacao-api.openapi.yaml), [staff-acessos-api](contracts/staff-acessos-api.openapi.yaml), [oidc](contracts/oidc.md); `docs/contratos/token.md` e `erros.md` fechados; **fluxos para o front** `00`–`08`, `10` alterados e `13-staff-acessos.md` novo; CRM e Bot avisados do token final.
- [x] **Art. VIII** Migrações só aditivas (`AdicionarIdentidade`, `AdicionarChavesDataProtection`).
- [x] **Art. IX** Pacotes novos `OpenIddict.AspNetCore` e `OpenIddict.EntityFrameworkCore` 7.10.0 e download da lista de senhas comuns (SecLists, MIT): **aprovados pelo Lucas no G2 (02/12)**.
- [x] **Art. X** Observabilidade: registro de autenticação; logs com `EmpresaId`, `AcessoId`, `CorrelationId`; aviso no log a cada uso da chave do staff.
- [x] **Art. XI** Segurança: hash de senha; códigos e tokens de link só como hash; mensagem única com tempo igual; bloqueio; rate limiting; CSRF; cookies `HttpOnly`/`Secure`; `SameSite=None` só em Staging; chaves de assinatura e Data Protection por secret e protegidas; token do convite fora da URL; forwarded headers só de proxy confiável.
- [x] **Art. XII** Gates: G1 aprovado; G2 = este plano + tasks + analyze.

Mudanças na fundação: política `Staff` aceita dois esquemas (R10); teste de arquitetura `[AdministrativeAccess]` passa a cobrir `Controllers/Identidade` do staff; `UsuarioDoRequest` lê o token; Data Protection sai do diretório local em Staging/Production (R12).

## Project Structure

### Documentation (this feature)

```text
specs/003-login-unico/
├── spec.md · plan.md · research.md · data-model.md · quickstart.md
├── contracts/autenticacao-api.openapi.yaml · staff-acessos-api.openapi.yaml · oidc.md
├── checklists/requirements.md
└── tasks.md              # /speckit-tasks
```

### Source Code (repository root)

```text
src/Tarsys.Backoffice.Domain/Identidade/Pessoas/        # Pessoa (senha, bloqueio, 2FA), PoliticaSenha
src/Tarsys.Backoffice.Domain/Identidade/Acessos/        # Acesso, Cargo, SituacaoAcesso, Usuario (valor)
src/Tarsys.Backoffice.Domain/Identidade/Sessoes/        # SessaoLogin, CodigoVerificacao, TokenUsoUnico, RegistroAutenticacao
src/Tarsys.Backoffice.Application/Identidade/           # portas (repositórios, IHashSenha, IGeradorSegredo, IRevogacaoSessoes)
src/Tarsys.Backoffice.Application/Identidade/Features/Autenticacao/{Entrar,ConfirmarCodigo,ReenviarCodigo,TrocarSenha,EsqueciSenha,ConsultarConvite,Ativar,RedefinirSenha,Sair,ObterSessao}/
src/Tarsys.Backoffice.Application/Identidade/Features/Oidc/{Autorizar,RenovarToken,EncerrarSessao}/
src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/{CriarAcesso,EditarAcesso,MudarSituacaoAcesso,GerarSenhaProvisoria,ReenviarConvite,ListarAcessos,ObterAcesso,CriarStaff}/
src/Tarsys.Backoffice.Application/Gestao/Contratos/IGestaoConsulta.cs
src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/{Configurations,Migrations}/   # inclui OpenIddict
src/Tarsys.Backoffice.Infrastructure/Persistence/Comum/                                    # ChaveDataProtection
src/Tarsys.Backoffice.Infrastructure/Email/Modelos/      # convite, código, redefinição, aviso de bloqueio
src/Tarsys.Backoffice.Api/Controllers/Identidade/        # AutenticacaoController, OidcController (passthrough), StaffAcessosController
src/Tarsys.Backoffice.Api/Seguranca/                     # OpenIddict, cookies, CSRF, rate limiting, forwarded headers, hash de senha, Data Protection no banco
src/Tarsys.Backoffice.Api/Comandos/                      # criar-staff, gerar-certificado
src/Tarsys.Backoffice.Api/Recursos/senhas-comuns.txt     # embutido (R6)
tests/... UnitTests (Domain/Identidade, Application/Identidade), IntegrationTests (Identidade/, Oidc/, Seguranca/), ArchitectureTests
docs/front/00–08 · 10 (alterados) · 13-staff-acessos.md (novo) · docs/contratos/token.md · erros.md · docs/adr/0014
```

**Structure Decision**: a da 001/002 (`docs/padroes/README.md`), módulo `Identidade` espelhando o `Gestao`, com a pasta `Comandos/` nova na API.

## Complexity Tracking

| Ponto | Por que é necessário | Alternativa mais simples recusada porque |
|---|---|---|
| Servidor OIDC próprio (OpenIddict) | Um login para vários produtos, tokens validados sem chamar o Backoffice (ADR-0002/0004) | JWT caseiro: reinventaria PKCE, refresh, descoberta e JWKS |
| Sessão de login própria além das autorizações do OpenIddict | Etapas (código, troca de senha), ocioso e máximo por cargo, sair de todos os produtos | Só as autorizações do OpenIddict não guardam etapa nem início da sessão |
| Data Protection no banco | Disco do Render é efêmero; restart não pode derrubar sessões (SC-008) | Diretório local perde as chaves a cada deploy |
| Hash do Identity sem `UserManager` | Transação única, domínio sem dependência, regras por parâmetro | `UserManager` grava sozinho e impõe bloqueio/2FA próprios (R2) |

## Próximos passos

1. `/speckit-tasks` → `/speckit-analyze` → G2 (aprovar: pacotes R1, mudança da ADR-0002 R2, download da lista R6).
2. Secrets novos no Render quando o serviço existir (quickstart, seção Homologação).

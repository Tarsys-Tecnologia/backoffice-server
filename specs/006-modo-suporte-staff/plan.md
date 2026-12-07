# Implementation Plan: Modo suporte do staff

**Branch**: `006-modo-suporte-staff` | **Date**: 2026-12-06 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/006-modo-suporte-staff/spec.md` (aprovada no G1 em 2026-12-06, Q1–Q6 A)

**Status**: G2 aprovado em 2026-12-06 (Lucas: "G2 aprovado e pode commitar"). Nenhum pacote novo. **Uma migração** (Identidade: tabela `SessaoSuporte` e coluna `RegistroAutenticacao.SessaoSuporteId`).

## Summary

Deixa o staff da Tarsys entrar no CRM ou no Bot de um cliente com motivo, prazo e registro:

- **Sessão de suporte** (`SessaoSuporte`, schema `identidade`): abrir, listar, detalhar e encerrar por `/api/v1/suporte/sessoes*`, só o staff com token (a chave não abre nem encerra). Uma ativa por staff, empresa e produto (Q3); qualquer staff encerra (Q4); situação calculada pela hora (R1).
- **Authorize com `suporte_sessao_id`** só no `crm-web` e no `bot-web` (Q1): um caminho novo dentro do `EmitirToken` da 003 confere a sessão de login do staff, a sessão de suporte (dele, ativa, mesmo produto) e a empresa/licença do cliente (Q6) (R4).
- **Token de suporte**: `tenant_id` do cliente, `cargo = Administrador`, `unidades = "*"`, `act = { sub, name, suporte_id }`; `exp` e refresh nunca passam do fim da sessão (R5).
- **Encerramento antes do prazo** (manual ou pela revogação do acesso do staff): `AcessoRevogado` v1 com o motivo novo `SuporteEncerrado` para o produto da sessão; renovação recusada pela conferência da sessão (Q2, R6).
- **Registro de autenticação** com eventos de suporte e o id da sessão (R7); `urlEntrada` do produto por configuração (Q5, R3).

Decisões em [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10 (SDK 10.0.404).

**Primary Dependencies**: as da 001–005 (EF Core + Npgsql, OpenIddict 7.10.0, FluentValidation, Scalar.AspNetCore). **Nenhum pacote novo.**

**Storage**: PostgreSQL. Migração `AdicionarSessaoSuporte` no `IdentidadeDbContext` ([data-model.md](data-model.md)): uma tabela e uma coluna nula; sem mudança de dados existentes.

**Testing**: xUnit v3 + AwesomeAssertions + NSubstitute + Testcontainers (Postgres + Mailpit). `ClienteOidc` (login real com código do e-mail e PKCE), `RelogioDeTeste` (prazo), `ReceptorWebhookFalso` (`AcessoRevogado`), `OperacoesOpenApi` (contrato).

**Target Platform**: Linux (Docker). Homologação no Render (ADR-0013).

**Project Type**: web-service.

**Performance Goals**: o authorize de suporte acrescenta duas leituras por chave (sessão de suporte e licença) ao authorize normal; lista de até 100 sessões abaixo de 100 ms no servidor.

**Constraints**:
- Nenhum token de suporte vale depois do `FimPrevisto` (FR-011).
- O `suporte_sessao_id` só serve ao staff que abriu a sessão (FR-009).
- O login normal dos produtos não muda (SC-005).

**Scale/Scope**: poucos staffs e poucas sessões por dia no piloto.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.* Resultado: **passa**, antes e depois do desenho.

- [x] **Art. I** Núcleo genérico: o modo suporte vale igual para toda empresa cliente e para CRM e Bot; nada por cliente.
- [x] **Art. II** Isolamento: o token de suporte tem o `tenant_id` de uma empresa só; o authorize confere que a sessão é do staff logado e do produto pedido; teste de cada recusa (FR-025). As rotas de suporte são do staff (sem filtro por empresa, como toda a API do staff), auditadas.
- [x] **Art. III** Módulos: tudo na Identidade; a Gestao só é lida pela `IGestaoConsulta` (+ `EmpresasAsync(ids)`); `SessaoSuporte.EmpresaId` sem FK entre schemas.
- [x] **Art. IV** Configuração: duração pelo parâmetro `auth.suporte.duracaoMinutos` (já existe); `Suporte:UrlEntrada:<PRODUTO>` por ambiente, validado na partida (R3).
- [x] **Art. V** Controllers finos + CQRS: `StaffSuporteController` com um command ou query por rota; o authorize continua no `OidcController` com o `EmitirTokenCommand`.
- [x] **Art. VI** Test-first: domínio e `EmitirToken` (suporte) em unitário; rotas, authorize, prazos, encerramento e "Pronto quando" em integração antes do código.
- [x] **Art. VII** Contratos:
  - novo: [suporte-api](contracts/suporte-api.openapi.yaml), conferido contra o OpenAPI gerado;
  - `docs/contratos/token.md`: token de suporte definido (aditivo, a claim `act` já estava no contrato);
  - `AcessoRevogado` v1: motivo `SuporteEncerrado` (aditivo, aprovado na Q2); exemplo e README dos eventos;
  - aviso ao CRM e ao Bot (entra no relatório do G5): `act`, `SuporteEncerrado` e a rota de entrada de suporte;
  - fluxos para o front: `15` novo; `00`, `01`, `07` e `README` ajustados.
- [x] **Art. VIII** Migração versionada, revisada e aditiva (tabela nova e coluna nula); `Down` desfaz.
- [x] **Art. IX** Sem pacote novo.
- [x] **Art. X** Observabilidade: registro de autenticação com o id da sessão (R7); log estruturado de abrir, encerrar e recusa; nenhuma métrica nova.
- [x] **Art. XI** Segurança:
  - 2FA do staff obrigatório (cargo privilegiado, 003);
  - o id da sessão na URL não basta: precisa da sessão de login do mesmo staff (FR-009);
  - recusas com descrição genérica, motivo só no registro;
  - token limitado ao fim da sessão e derrubado no encerramento (Q2);
  - a chave provisória não abre nem encerra sessão (FR-007).
- [x] **Art. XII** Gates: G1 aprovado; G2 = este plano + tasks + analyze.

Mudanças na fundação:
- `EmitirTokenCommand`/`DadosToken` ganham o caminho de suporte (sem ele, nada muda).
- `RevogacaoSessoes` encerra as sessões de suporte quando o acesso revogado é `StaffTarsys`.
- `IGestaoConsulta` ganha `EmpresasAsync(ids)`.

## Project Structure

### Documentation (this feature)

```text
specs/006-modo-suporte-staff/
├── spec.md · plan.md · research.md · data-model.md · quickstart.md
├── contracts/suporte-api.openapi.yaml
├── checklists/requirements.md
└── tasks.md              # /speckit-tasks
```

### Source Code (repository root)

```text
src/Tarsys.Backoffice.Domain/Identidade/Suporte/SessaoSuporte.cs                     # agregado (R1)
src/Tarsys.Backoffice.Domain/Identidade/Sessoes/RegistroAutenticacao.cs              # eventos + SessaoSuporteId (R7)
src/Tarsys.Backoffice.Application/Identidade/Features/Suporte/SessoesSuporte.cs      # abrir, encerrar (commands)
src/Tarsys.Backoffice.Application/Identidade/Features/Suporte/ConsultasSuporte.cs    # listar, obter (queries, DTOs)
src/Tarsys.Backoffice.Application/Identidade/Features/Oidc/EmitirToken.cs            # caminho de suporte (R4, R5)
src/Tarsys.Backoffice.Application/Identidade/Portas.cs                               # ISessaoSuporteRepositorio, IEnderecosSuporte
src/Tarsys.Backoffice.Application/Contratos/IGestaoConsulta.cs                       # EmpresasAsync(ids)
src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/...                      # configuração EF, repositório, consultas, migração
src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/RevogacaoSessoes.cs      # encerra sessões do staff (R6)
src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/GestaoConsulta.cs            # EmpresasAsync
src/Tarsys.Backoffice.Api/Controllers/Identidade/StaffSuporteController.cs           # /api/v1/suporte/sessoes*
src/Tarsys.Backoffice.Api/Controllers/Identidade/OidcController.cs                   # suporte_sessao_id, act, claim interna
src/Tarsys.Backoffice.Api/Seguranca/SuporteOpcoes.cs                                 # Suporte:UrlEntrada (R3)
tests/... UnitTests/Domain/Identidade/SessaoSuporteTests.cs
          UnitTests/Application/Identidade/EmitirTokenSuporteTests.cs
          IntegrationTests/Suporte/ (cenário, rotas, authorize, prazos, encerramento, pronto quando)
          IntegrationTests/Contratos/ContratoSuporteTests.cs (+ eventos e token)
docs/front/15 (novo) · 00 · 01 · 07 · README
docs/contratos/token.md · eventos/AcessoRevogado.v1.schema.json · eventos/exemplos · eventos/README.md
docs/adr/0011 · docs/produto/visao-e-arquitetura.md · docs/padroes/README.md · docs/processo/homologacao-render.md
```

**Structure Decision**: a da 001–005 (`docs/padroes/README.md`). Pasta de feature nova `Identidade/Features/Suporte/` e pasta de testes `IntegrationTests/Suporte/`.

## Complexity Tracking

| Ponto | Por que é necessário | Alternativa mais simples recusada porque |
|---|---|---|
| Caminho de suporte dentro do `EmitirToken` | Reaproveita a conferência da sessão de login, ocioso, máximo e atividade da 003 | Um command separado duplicaria essas regras e poderia divergir |
| Revogação lógica (conferir a sessão a cada renovação) | Derruba só os tokens daquela sessão de suporte | Revogar no OpenIddict pelo `sub` derrubaria o painel do staff e as outras sessões dele |
| `AcessoRevogado` com motivo novo | O token já emitido cai no encerramento (Q2) | Só o prazo deixaria até 10 min de acesso depois de encerrar |

## Riscos

- **Regressão no login normal** ao mexer no `EmitirToken` e no `OidcController`: mitigado pelo caminho sem `SuporteSessaoId` idêntico ao de hoje e pelos testes da 003/004/005 (SC-005).
- **Claim `act` em JSON no JWT**: o formato depende de como o OpenIddict serializa claims JSON; um teste de contrato lê o token só com o JWKS e confere que `act` é um objeto (R5).
- **Consumidores que validam o enum do `AcessoRevogado`**: o motivo novo pode quebrar quem valida o schema antigo; CRM e Bot ainda não estão em produção e recebem o aviso (Q2).
- **Sem front de produto para testar à mão**: a prova é automática (`bot-web` do servidor de teste); o manual espera a rota de entrada no front do Bot.
- **Corrida no "uma ativa por empresa e produto"**: dois cliques simultâneos podem abrir duas sessões; efeito inofensivo e aceito (R2).

## O que depende do CRM e do Bot (fora deste repositório)

- Aceitar a claim `act` e criar o usuário local de suporte, que não conta para `MaxUsuarios`, e gravar o `act` na auditoria (`token.md`, passo 6).
- Aceitar `AcessoRevogado` com `motivo = "SuporteEncerrado"`.
- Uma rota de entrada de suporte no front que inicie o authorize com `suporte_sessao_id`, e a faixa "Modo suporte Tarsys — <act.name>". O endereço vai para `Suporte:UrlEntrada:<PRODUTO>` no Backoffice.
- Nada disso bloqueia a 006: os testes daqui usam os clientes do servidor de teste.

## Próximos passos

1. `/speckit-tasks` → `/speckit-analyze` → G2.
2. Na homologação, quando houver a rota no front do Bot: `Suporte__UrlEntrada__TARSYSBOT` no Render (o Lucas aplica; eu só oriento).

# Tasks: Modo suporte do staff

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: **OBRIGATÓRIOS** (constituição Art. VI). Toda task de código vem depois de uma task de teste que precisa FALHAR antes da implementação. Registre a evidência do vermelho sob a task (`> Evidência red: <comando + saída resumida>`).

**Formato**: `- [ ] Txxx [P?] [USn?] descrição com caminho`. Caminhos: `src/Tarsys.Backoffice.{Api,Application,Domain,Infrastructure}/`, `tests/Tarsys.Backoffice.{UnitTests,IntegrationTests,ArchitectureTests}/`.

**Pré-condição**: G2 aprovado em 2026-12-06 (Lucas: "G2 aprovado e pode commitar"). Nenhum pacote novo. Uma migração (`AdicionarSessaoSuporte`, Identidade).

---

## Phase 1: Setup

- [X] T001 [P] `ClienteOidc.AutorizarAsync` aceita parâmetros extras do authorize (para `suporte_sessao_id`) sem mudar as chamadas atuais, em `tests/Tarsys.Backoffice.IntegrationTests/Infra/ClienteOidc.cs` — research R9
  > Evidência red: infraestrutura de teste (sem comportamento próprio); as chamadas existentes continuam compilando e a suíte da 003–005 passou (712/712).
- [X] T002 [P] Cenário de teste `CenarioSuporte`: staff da `TARSYS` logado no `backoffice-web` com código do e-mail (navegador guardado para o authorize seguinte), segundo staff, empresa do piloto com licença `Trial` do `TARSYSBOT` e do `CRM`, empresa sem licença do Bot, Administrador comum; helpers para abrir sessão, autorizar `bot-web`/`crm-web` com `suporte_sessao_id` e trocar o código, em `tests/Tarsys.Backoffice.IntegrationTests/Suporte/CenarioSuporte.cs` — research R9
  > Evidência red: helper de teste; usado pelos testes da US1 (T011, T012), que ficaram vermelhos antes da implementação.
- [X] T003 [P] Configuração de teste `Suporte:UrlEntrada:TARSYSBOT` (com `{id}`) na `BackofficeFactory`, sem `CRM` (para o caso `urlEntrada = null`), em `tests/Tarsys.Backoffice.IntegrationTests/Infra/` — research R3
  > Evidência red: configuração de teste; o `EnderecosSuporteTests` (T009) cobre a leitura e a validação.

---

## Phase 2: Foundational (bloqueia as histórias)

### Testes primeiro

- [X] T004 [P] Unitário: `SessaoSuporte` — `Abrir` valida motivo (10–500 após `Trim`), produto (`CRM`/`TARSYSBOT`) e duração; `Situacao(agora)` dá `Ativa` antes do fim, `Expirada` no fim e depois, `Encerrada` após `Encerrar`; `Encerrar` fora de `Ativa` → `CONFLITO`; grava quem e o motivo, em `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/SessaoSuporteTests.cs` — data-model, research R1
  > Evidência red: `dotnet build tests/Tarsys.Backoffice.UnitTests` → `error CS0234: O nome de tipo ou namespace 'Suporte' não existe no namespace 'Tarsys.Backoffice.Domain.Identidade'` (o teste escrito antes da entidade). Verde: 14/14.
- [X] T005 [P] Arquitetura: `SessaoSuporte` no Domain sem dependência externa; `StaffSuporteController` com `[AdministrativeAccess]` (regra que já existe passa a cobrir o controller novo), em `tests/Tarsys.Backoffice.ArchitectureTests/` — Art. III, V
  > Evidência red: sem teste novo — as regras de `AcessoAdministrativoTests` e de dependência do Domain já varrem todo controller e todo tipo do Domain; o `StaffSuporteController` (T015) entra nelas automaticamente. Ver `revisao.md`.

### Implementação

- [X] T006 `SessaoSuporte` (fábrica, situação calculada, encerrar) em `src/Tarsys.Backoffice.Domain/Identidade/Suporte/SessaoSuporte.cs` (T004 verde)
- [X] T007 `RegistroAutenticacao`: eventos `SuporteAberto`, `SuporteEncerrado`, `SuporteEntrada`, `SuporteRecusado` e campo `SessaoSuporteId` (nulo) em `src/Tarsys.Backoffice.Domain/Identidade/Sessoes/RegistroAutenticacao.cs` — research R7
- [X] T008 Mapeamento EF de `SessaoSuporte` (tabela, tamanhos, `xmin`, FK para `Acesso`, índices) e da coluna nova; migração `AdicionarSessaoSuporte` gerada com `dotnet ef migrations add` e revisada (só `CreateTable`, `AddColumn`, índices; `Down` desfaz), em `src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/` — data-model, Art. VIII
  > Evidência: `MigracaoSessaoSuporteTests` sobe, desce para `20261202105022_AdicionarIdentidade` e sobe de novo num banco à parte. Honestidade: a migração foi gerada antes desse teste, então ele não teve vermelho próprio.
- [X] T009 Porta `ISessaoSuporteRepositorio` (obter, ativa igual, ativas do staff, adicionar) e `IEnderecosSuporte` (`UrlEntrada(produto, id)`) em `src/Tarsys.Backoffice.Application/Identidade/Portas.cs`; implementações na Infrastructure; `SuporteOpcoes` com validação na partida (URL absoluta, `{id}`, `https` fora de Development/Testes) em `src/Tarsys.Backoffice.Api/Seguranca/SuporteOpcoes.cs` — research R3
  > Evidência red: `EnderecosSuporteTests` escrito antes de `EnderecosSuporte` → `error CS0246` (tipo inexistente). Verde: 8/8. Desvio: a leitura e a validação ficaram em `src/Tarsys.Backoffice.Infrastructure/Seguranca/EnderecosSuporte.cs` (não em `Api/Seguranca/SuporteOpcoes.cs`) para o teste unitário alcançar; o `Program.cs` falha na partida com as mensagens da validação.
- [X] T010 `IGestaoConsulta.EmpresasAsync(ids)` em `src/Tarsys.Backoffice.Application/Contratos/IGestaoConsulta.cs` e `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/GestaoConsulta.cs` — research R8

**Checkpoint**: build sem aviso, migração aplicada no Testcontainers, suíte verde (003, 004 e 005 sem mudança). ✅ 2026-12-06: build `-warnaserror` 0 aviso, suíte 712/712.

---

## Phase 3: US1 — Staff entra no produto de um cliente (P1) 🎯 MVP

### Testes primeiro

- [X] T011 [P] [US1] Integração: abrir sessão — 201 com `id`, `iniciadaEm`, `fimPrevisto` = início + 60 min (parâmetro do Sistema; sobrescrita por empresa ignorada), `situacao = Ativa`, `urlEntrada` com o id (Bot) e `null` (CRM sem configuração); `Location`; 400 para motivo curto/longo/só espaços, produto `BACKOFFICE` e empresa `TARSYS`; 404 empresa inexistente; 403 com a chave `X-Chave-Staff`, com token de Administrador comum e com staff desativado; auditoria e `SuporteAberto` no registro com o id da sessão, em `tests/Tarsys.Backoffice.IntegrationTests/Suporte/AbrirSessaoSuporteTests.cs` — spec FR-001–FR-003, FR-007, FR-020, research R2, R3
  > Evidência red: `dotnet test tests/Tarsys.Backoffice.IntegrationTests -- --filter-class "*AbrirSessaoSuporteTests" --filter-class "*AuthorizeSuporteTests"` → 17/17 falhando (`expected 201/400/403/401, but found NotFound`; `abrir: NotFound`), rota inexistente. Verde: 17/17. Ajuste: o 403 do token do `conta-web` vem da política do staff com corpo vazio (padrão da 005); o teste confere só o status.
- [X] T012 [P] [US1] Integração: authorize do `bot-web` com `suporte_sessao_id` no navegador do staff → código; token validado só com o JWKS tem `aud = TARSYSBOT`, `sub`/`pessoa_id`/`name`/`preferred_username` do staff, `tenant_id` do cliente, `cargo = Administrador`, `unidades = "*"`, `amr` com `otp` e `act` objeto `{ sub, name, suporte_id }`; renovação mantém as claims; `SuporteEntrada` no registro; staff ainda sem login → front de login com o `retorno` contendo `suporte_sessao_id` e, depois do login, o código; licença `Suspensa` entra, em `tests/Tarsys.Backoffice.IntegrationTests/Suporte/AuthorizeSuporteTests.cs` — spec FR-008–FR-013, research R4, R5
  > Evidência red: na mesma execução do T011 (abrir devolvia 404). Verde junto com o T017.
- [X] T013 [P] [US1] Unitário: `EmitirTokenHandler` com `SuporteSessaoId` — dados do token de suporte (empresa, cargo, unidades, audiência, `Suporte`) e os produtos do staff e `MaxUsuarios` não conferidos; sem `SuporteSessaoId`, resultado idêntico ao de hoje, em `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/EmitirTokenSuporteTests.cs` — research R4
  > Evidência red: `dotnet build tests/Tarsys.Backoffice.UnitTests` → `CS0103 RecusaSuporte`, `CS0246 DadosSuporte`, `CS1729 EmitirTokenCommand não contém um construtor que aceita 4 argumentos`. Verde: unitários 385/385. Motivos internos `SessaoInexistente` e `IdInvalido` acrescentados à lista do R7 (confirmado pelo Lucas).

### Implementação

- [X] T014 [US1] `AbrirSessaoSuporteCommand` + validator + handler (staff relido do banco, ordem de erros do R2, 409 com o id ativo, duração do Sistema, registro `SuporteAberto`) em `src/Tarsys.Backoffice.Application/Identidade/Features/Suporte/SessoesSuporte.cs` — research R2
- [X] T015 [US1] `StaffSuporteController` `POST /api/v1/suporte/sessoes` (`sub` do token; sem `sub` → 403) em `src/Tarsys.Backoffice.Api/Controllers/Identidade/StaffSuporteController.cs` (T011 verde)
- [X] T016 [US1] `EmitirTokenCommand.SuporteSessaoId` e `DadosToken.Suporte`; caminho de suporte no `EmitirTokenHandler` (conferências 1–5 do R4) em `src/Tarsys.Backoffice.Application/Identidade/Features/Oidc/EmitirToken.cs` (T013 verde)
- [X] T017 [US1] `OidcController`: lê `suporte_sessao_id` no authorize, grava a claim interna `suporte_sessao_id` (destino vazio) e o `act` (JSON, só access token), repassa a claim na troca do código e na renovação; registro `SuporteEntrada` no authorize, em `src/Tarsys.Backoffice.Api/Controllers/Identidade/OidcController.cs` (T012 verde) — research R4, R5, R7

**Checkpoint**: US1 sozinha já permite ao staff entrar no Bot do cliente. ✅ 2026-12-07: suíte 742/742, format limpo.

---

## Phase 4: US4 — Recusas no authorize de suporte (P1)

- [X] T018 [P] [US4] Integração: `access_denied` sem código e `SuporteRecusado` com o motivo interno para: sessão de outro staff; Administrador comum usando o id; `crm-web` com sessão do `TARSYSBOT`; id inexistente e id malformado; sessão encerrada; sessão expirada (relógio); empresa desativada; licença cancelada; `suporte_sessao_id` no `backoffice-web` e no `conta-web`; e o login normal do `bot-web` sem o parâmetro continua recusando o staff (003), em `tests/Tarsys.Backoffice.IntegrationTests/Suporte/RecusasSuporteTests.cs` — spec FR-008, FR-009, FR-025, research R4, R7
  > Evidência red: com a US1 sem o registro de recusa, `dotnet test ... -- --filter-class "*RecusasSuporteTests"` → 9/10 falhando (`Expected ... count(*) ... SuporteRecusado ... to be 1L`); o login normal do Bot já recusava o staff (passou). Verde: 10/10.
- [X] T019 [US4] Registro `SuporteRecusado` com motivo interno no caminho de recusa do `EmitirToken`/`OidcController`, descrição externa genérica (T018 verde) — research R7

---

## Phase 5: US2 — A sessão acaba no prazo ou no encerramento (P1)

### Testes primeiro

- [X] T020 [P] [US2] Integração: prazo — com o relógio a 5 min do fim, o `exp` do access token e do id token é ≤ `fimPrevisto` e o refresh não passa dele; depois do fim, renovação `invalid_grant` e novo authorize `access_denied`; nenhum `AcessoRevogado` no receptor (FR-016), em `tests/Tarsys.Backoffice.IntegrationTests/Suporte/PrazoSuporteTests.cs` — spec FR-011, FR-012, FR-016, research R5
  > Evidência red: `dotnet test ... -- --filter-class "*PrazoSuporteTests" ...` → falhou na segunda renovação (`ID2018 refresh token no longer valid`): erro do próprio teste (adiantava 30 min, exatamente a validade do refresh). Corrigido para 29 min; os prazos (T024) já tinham entrado na US1 (T016/T017), então este teste não teve vermelho próprio do código. Verde.
- [X] T021 [P] [US2] Integração: encerrar — qualquer staff encerra (204), grava `encerradaEm`, `encerradaPor`, `Manual`, auditoria e `SuporteEncerrado`; renovação seguinte `invalid_grant`; o receptor de teste recebe `AcessoRevogado` v1 (`tenantId` do cliente, `acessoId` do staff, `motivo = SuporteEncerrado`, `revogadoEm` em segundos) só para o produto da sessão; a sessão do staff no painel e outra sessão de suporte dele continuam valendo; encerrar de novo ou depois do prazo → 409; id inexistente → 404; chave → 403, em `tests/Tarsys.Backoffice.IntegrationTests/Suporte/EncerrarSessaoSuporteTests.cs` — spec FR-005, FR-014, research R6
  > Evidência red: `POST /api/v1/suporte/sessoes/{id}/encerrar` → `expected 204, but found NotFound` (e 403 da chave → 404). Verde: 2/2.
- [X] T022 [P] [US2] Integração: desativar o staff (e, em outro caso, trocar a senha dele) com duas sessões de suporte ativas em empresas diferentes → as duas `Encerrada` com `AcessoDoStaffRevogado`, um `AcessoRevogado` por sessão, renovações recusadas, em `tests/Tarsys.Backoffice.IntegrationTests/Suporte/StaffRevogadoTests.cs` — spec FR-015, research R6
  > Evidência red: `expected count(*) ... AcessoDoStaffRevogado to be 2L, but found 0L` (desativar e senha provisória). Verde: 2/2.
- [X] T023 [P] [US2] Integração: abrir de novo para a mesma empresa e produto com uma ativa → 409 com o id no `detail`; para outro produto ou outra empresa → 201; depois de encerrar ou expirar → 201, em `tests/Tarsys.Backoffice.IntegrationTests/Suporte/SessaoAtivaUnicaTests.cs` — spec FR-004, Q3
  > Evidência red: o 409 já vinha da US1; falhou no encerrar (`expected 204, but found NotFound`). Verde.

### Implementação

- [X] T024 [US2] Prazos do token de suporte (`min` do access, id e refresh com o `FimPrevisto`) no `EmitirTokenHandler` e no `OidcController` (T020 verde) — research R5
- [X] T025 [US2] `EncerrarSessaoSuporteCommand` + handler (`Encerrar`, `AcessoRevogado` na outbox com o motivo `SuporteEncerrado`, registro `SuporteEncerrado`) e `POST /api/v1/suporte/sessoes/{id}/encerrar`; `RevogacaoProdutos` aceita o motivo novo (T021 e T023 verdes) — research R6
- [X] T026 [US2] `RevogacaoSessoes`: quando o acesso é `StaffTarsys`, encerra as sessões de suporte ativas com `AcessoDoStaffRevogado` e grava um `AcessoRevogado` por sessão, em `src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/RevogacaoSessoes.cs` (T022 verde) — research R6

---

## Phase 6: US3 — Registro das sessões (P2)

- [X] T027 [P] [US3] Integração: lista com filtros por empresa, staff, produto e situação (`Ativa`, `Encerrada`, `Expirada` pela hora do relógio), ordem `iniciadaEm` desc, paginação e `total`, `empresa` com código e nome, `encerradaPor` nulo na revogação; detalhe igual ao item e 404 inexistente; tokens que não são do staff (Administrador do `conta-web`, `bot-web`, `crm-api`) → 403; sem credencial → 401; a chave `X-Chave-Staff` lista e consulta (fora de Production, como o resto da API do staff), em `tests/Tarsys.Backoffice.IntegrationTests/Suporte/ConsultaSessoesSuporteTests.cs` — spec FR-006, FR-017, FR-018, FR-021, research R8
  > Evidência red: com a US3 tirada do código, `dotnet test ... -- --filter-class "*ConsultaSessoesSuporteTests"` → 2/2 falhando (`expected 200, but found MethodNotAllowed`). Verde: 2/2. Desvio pequeno: a expiração é feita pondo `FimPrevisto` no passado (SQL), não com o relógio de teste; a hora do relógio entra no "Pronto quando" (T032).
- [X] T028 [US3] `ListarSessoesSuporteQuery`/`ObterSessaoSuporteQuery` com validator, projeção `AsNoTracking`, situação no SQL e empresas pela `EmpresasAsync`; `GET` no `StaffSuporteController`, em `src/Tarsys.Backoffice.Application/Identidade/Features/Suporte/ConsultasSuporte.cs` e na Infrastructure (T027 verde) — research R8
  > Nota: a consulta lê a entidade com `AsNoTracking` (filtros e situação no SQL) e o handler monta o DTO, porque a empresa vem da Gestao numa segunda consulta; não é projeção direta para DTO. Ver `revisao.md`.

---

## Phase 7: Contratos e "Pronto quando"

- [X] T029 [P] Contrato: rotas e métodos de `contracts/suporte-api.openapi.yaml` iguais aos do OpenAPI gerado, em `tests/Tarsys.Backoffice.IntegrationTests/Contratos/ContratoSuporteTests.cs` — spec FR-022
  > Evidência red: `ContratoSuporteTests` → `expected geradas to be a collection with 4 item(s), but {"POST /api/v1/suporte/sessoes", "POST .../encerrar"}`. Verde.
- [X] T030 [P] Contrato: `AcessoRevogado.v1.schema.json` aceita `SuporteEncerrado` e o exemplo novo `docs/contratos/eventos/exemplos/AcessoRevogado.suporte-encerrado.json` passa no schema; o evento real do encerramento passa no schema, em `tests/Tarsys.Backoffice.IntegrationTests/Contratos/ContratoEventosTests.cs` — spec FR-023
  > Evidência red: `ValidadorSchemaTests.Exemplo_ValidoPeloSchema(... AcessoRevogado.suporte-encerrado.json)` → `FileNotFoundException`. O evento real do encerramento passa no schema em `EncerrarSessaoSuporteTests` (T021). Verde.
- [X] T031 Schema `AcessoRevogado.v1` com o motivo novo e o exemplo (T030 verde), em `docs/contratos/eventos/`
  > Ordem: o motivo no schema entrou junto com a US2 (o teste do T021 já validava o evento real contra o schema); o exemplo entrou aqui, depois do vermelho do T030.
- [X] T032 [P] "Pronto quando": staff com 2FA abre a sessão para a empresa do piloto no `TARSYSBOT`, o `bot-web` entra com `suporte_sessao_id`, o token validado só com o JWKS tem `tenant_id` e `act`; com o relógio depois do prazo, renovação `invalid_grant`, novo authorize `access_denied` e a sessão `Expirada` na lista, em `tests/Tarsys.Backoffice.IntegrationTests/Suporte/ProntoQuandoSuporteTests.cs` — spec FR-024, SC-001
  > Evidência red: com a US3 tirada, falhou no fim (`GET /api/v1/suporte/sessoes/{id}` → 404); com ela, 401 porque o token do painel (10 min) venceu no relógio adiantado — a consulta final passou a usar a chave do staff, que só lê. Verde.

---

## Phase 8: Docs e polimento

- [X] T033 [P] `docs/front/15-modo-suporte-staff.md` (novo): painel (abrir, 409 com a ativa, lista, detalhe, encerrar, `urlEntrada` nula) e front do produto (rota de entrada, authorize com `suporte_sessao_id`, faixa com `act.name`, fim da sessão e `access_denied`); motivo sem dados pessoais além do necessário — spec "Fluxos para o front", SC-006
- [X] T034 [P] `docs/front/00`, `01`, `07` e `README` conforme a tabela da spec
- [X] T035 [P] `docs/contratos/token.md` (token de suporte definido, prazos, credencial de integração por empresa → "previsto, sem número") e `docs/contratos/eventos/README.md` (motivo `SuporteEncerrado`) — nota do G1, FR-023
- [X] T036 [P] ADR-0011 para **Aceita** com Q1–Q6; visão §7.6 e §7.8 com as marcas; `docs/padroes/README.md` (seção 006); `docs/processo/homologacao-render.md` (`Suporte__UrlEntrada__*`) — research R10
- [X] T037 Checklist final (constituição §13): `dotnet build -warnaserror`, `dotnet format --verify-no-changes`, `dotnet test` (suíte inteira, SC-005), migração revisada, links dos docs conferidos; quickstart seguido; `revisao.md` com o que mudou em relação ao plano
  > Resultado 2026-12-07: `dotnet build -warnaserror` 0 aviso / 0 erro; `dotnet format --verify-no-changes` limpo; `dotnet test` 766/766 (unitários, arquitetura e integração; 003, 004 e 005 sem mudança); migração revisada (só aditiva, `Down` testado); links dos docs novos e alterados conferidos. Quickstart: a parte automática passou; a manual espera o front do Bot com a rota de entrada (Q5). Revisão em [revisao.md](revisao.md).

---

## Dependências e ordem

- Setup (T001–T003) e Foundational (T004–T010) antes de tudo.
- US1 (T011–T017) antes de US4 (T018–T019) e US2 (T020–T026): as recusas e o prazo usam o authorize de suporte.
- US3 (T027–T028) depende só da Foundational e da abertura (T014–T015).
- T031 depois de T030; T025 usa o schema novo só no teste T030 (a gravação não depende do schema).
- Phase 7 depois das histórias; Phase 8 por último (T033–T036 em paralelo, T037 fecha).

## Paralelo

- T001, T002, T003 juntas; T004 e T005 juntas.
- Testes de cada fase marcados [P] juntos (arquivos diferentes).
- T033–T036 juntas.

## Estratégia

MVP = Foundational + US1 (o staff entra no Bot). Depois US4 (segurança), US2 (prazo e encerramento) e US3 (registro). O "Pronto quando" (T032) fecha a feature.

# Tasks: Gestão de acessos ("Minha empresa")

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: **OBRIGATÓRIOS** (constituição Art. VI). Toda task de código vem depois de uma task de teste que precisa FALHAR antes da implementação. Registre a evidência do vermelho sob a task (`> Evidência red: <comando + saída resumida>`).

**Formato**: `- [ ] Txxx [P?] [USn?] descrição com caminho`. Caminhos: `src/Tarsys.Backoffice.{Api,Application,Domain,Infrastructure}/`, `tests/Tarsys.Backoffice.{UnitTests,IntegrationTests,ArchitectureTests}/`.

**Pré-condição**: G2 aprovado em 2026-12-06 (Lucas: "G2 aprovado"). Nenhum pacote novo. Nenhuma migração. Antes da T001, trazer a `main` (com as correções da docs/login) para a branch, por merge (Lucas, 06/12).

---

## Phase 1: Setup

- [X] T001 [P] Tokens de teste do `conta-web` por ator, com o `ClienteOidc` da 003 (navegador + front de login + PKCE, escopo `backoffice.acessos`), e um cenário de base: empresas A e B, unidades A1, A2 e B1, Administrador e Gerente (A1) da A, Administrador da B, colaboradores em A1, A2 e A1+A2, em `tests/Tarsys.Backoffice.IntegrationTests/MinhaEmpresa/CenarioMinhaEmpresa.cs` — research R10
  
- [X] T002 [P] Configuração de teste do cliente `conta-web` (redirect do front de teste, escopo `backoffice.acessos`) na `BackofficeFactory`, em `tests/Tarsys.Backoffice.IntegrationTests/Infra/`
  

---

## Phase 2: Foundational (bloqueia as histórias)

### Testes primeiro

- [X] T003 [P] Unitário: `PoliticaAcessos` com a tabela do data-model inteira (ver, criar, mudar cargo, mesclar unidades, produtos, próprio acesso) para os três atores, em `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/PoliticaAcessosTests.cs` — research R1, R4, R6
  
- [X] T004 [P] Unitário: `ResolvedorAtor` — acesso inexistente, de outra empresa, `Pendente`/`Desativado`, cargo `Colaborador` → `PROIBIDO`; Gerente fica só com as unidades ativas, em `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/ResolvedorAtorTests.cs` — spec FR-003
  
- [X] T005 [P] Integração: política `MinhaEmpresa` — sem token 401; `X-Chave-Staff`, token de outro cliente, sem o escopo ou cargo `Colaborador` → 403; token do `conta-web` numa rota do staff → 403, em `tests/Tarsys.Backoffice.IntegrationTests/MinhaEmpresa/AutorizacaoMinhaEmpresaTests.cs` — spec FR-001, US3-4
  
- [X] T006 [P] Arquitetura: todo controller tem `[AdministrativeAccess]`, a política `ServicoConfiguracao` ou a `MinhaEmpresa`, ou está na lista pública, em `tests/Tarsys.Backoffice.ArchitectureTests/AcessoAdministrativoTests.cs` — research R2
  

### Implementação

- [X] T007 `AtorAcessos` e `ResolvedorAtor` em `src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/AtorAcessos.cs` (T004 verde)
  
- [X] T008 `PoliticaAcessos` em `src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/PoliticaAcessos.cs` (T003 verde)
  
- [X] T009 Commands e queries de acessos recebem o `AtorAcessos`; `StaffAcessosController` passa `AtorAcessos.Staff`; sem mudança de comportamento para o staff, em `Acessos.cs`, `ConsultasAcessos.cs` e `src/Tarsys.Backoffice.Api/Controllers/Identidade/StaffAcessosController.cs` (testes da 003 e 004 verdes, SC-004)
  
- [X] T010 Política `MinhaEmpresa` em `src/Tarsys.Backoffice.Api/Seguranca/MinhaEmpresa.cs` e registro no `Program`/DI (T005 e T006 verdes)
  

**Checkpoint**: build sem aviso, suíte verde (inclusive 003 e 004).

---

## Phase 3: US1 — Administrador cria e mantém os acessos (P1)

- [X] T011 [P] [US1] Integração: o Administrador lista (filtros, paginação, ordem por nome, `total`), vê o detalhe, cria Administrador, Gerente e Colaborador, altera cargo/unidades/produtos (409 com `versao` velha), desativa, reativa, gera senha provisória (`no-store`) e reenvia convite; último Administrador protegido; auditoria com o id e o nome de quem pediu; `AcessoRevogado` no receptor ao desativar, em `tests/Tarsys.Backoffice.IntegrationTests/MinhaEmpresa/AdministradorAcessosTests.cs` — spec FR-004, FR-011–FR-015, research R8
  
- [X] T012 [US1] `IConsultasAcessos.ListarPaginaAsync` (projeção, `AsNoTracking`, filtros e alcance no SQL, ordem nome + id) em `Application/.../ConsultasAcessos.cs` e `src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/ConsultasAcessos.cs` — research R3
  
- [X] T013 [US1] `MinhaEmpresaAcessosController` (`/api/v1/acessos*`, empresa do `tenant_id`, `PUT` com nome/e-mail/doisFatores atuais) em `src/Tarsys.Backoffice.Api/Controllers/Identidade/MinhaEmpresaAcessosController.cs` (T011 verde) — research R5
  

## Phase 4: US2 — Gerente cuida dos colaboradores das unidades dele (P1)

- [X] T014 [P] [US2] Integração: o Gerente cria `Colaborador` nas unidades dele (com e sem e-mail), não cria Gerente/Administrador nem dá unidade que não é dele (403), altera sem mexer nas unidades dos outros (mescla), não muda cargo (403), libera produto licenciado e recusa produto sem licença (422), vê o e-mail completo, desativa/reativa/senha provisória/reenvia convite; auditoria com o Gerente como autor, em `tests/Tarsys.Backoffice.IntegrationTests/MinhaEmpresa/GerenteAcessosTests.cs` — spec FR-005–FR-009, FR-012, research R4
  
- [X] T015 [US2] Ajustes nos handlers para as regras do Gerente que a T014 apontar (mescla no `EditarAcesso`, ordem de erros da R6) (T014 verde)
  

## Phase 5: US3 — Isolamento (P1)

- [X] T016 [P] [US3] Integração: teoria "ator × rota × alvo" (Administrador da B sobre acessos da A; Gerente A1 sobre colaborador só de A2, sobre Gerente e Administrador da A) → 404 em todas as rotas, sem mudar nada no banco (conferido antes e depois); lista do Gerente sem nenhum item fora do alcance; Gerente que perdeu a unidade ou foi rebaixado perde o poder no pedido seguinte, em `tests/Tarsys.Backoffice.IntegrationTests/MinhaEmpresa/IsolamentoMinhaEmpresaTests.cs` — spec FR-002, FR-003, FR-020, SC-002
  
- [X] T017 [US3] Correções que a T016 apontar (T016 verde)
  

## Phase 6: US4 — Dados da empresa para os seletores (P2)

- [X] T018 [P] [US4] Integração: `GET /api/v1/empresa` para o Administrador (todas as unidades) e o Gerente (só as dele); produtos com licença não cancelada, `vagasUsadas` conta Pendente + Ativo, `vagasTotal = null`, em `tests/Tarsys.Backoffice.IntegrationTests/MinhaEmpresa/EmpresaDoAtorTests.cs` — spec FR-016, FR-017, research R7
  
- [X] T019 [US4] Query `ObterEmpresaDoAtor` (usa a `IGestaoConsulta` + contagem própria) e `MinhaEmpresaController` em `src/Tarsys.Backoffice.Api/Controllers/Identidade/MinhaEmpresaController.cs` (T018 verde)
  

## Phase 7: US5 — Ninguém mexe no próprio acesso (P2)

- [X] T020 [P] [US5] Integração: Administrador e Gerente sobre o próprio acesso (alterar, desativar, reativar, senha provisória, reenviar convite) → 403 `CARGO_NAO_PERMITIDO`, nada muda; o `GET` do próprio acesso funciona para o Administrador, em `tests/Tarsys.Backoffice.IntegrationTests/MinhaEmpresa/ProprioAcessoTests.cs` — spec FR-010
  
- [X] T021 [US5] Correções que a T020 apontar (T020 verde)
  

---

## Phase 8: Contrato, ponta a ponta e documentação

- [X] T022 [P] Contrato: rotas e métodos de `contracts/minha-empresa-api.openapi.yaml` iguais aos do OpenAPI gerado, nos dois sentidos, com o `OperacoesOpenApi` da 004, em `tests/Tarsys.Backoffice.IntegrationTests/Contratos/ContratoMinhaEmpresaTests.cs` — spec FR-019
  
- [X] T023 "Pronto quando": Administrador cria Gerente → Gerente cria Colaborador sem e-mail → senha provisória → o colaborador entra e troca a senha → Gerente desativa → Gerente tenta criar outro Gerente e recebe `CARGO_NAO_PERMITIDO`, em `tests/Tarsys.Backoffice.IntegrationTests/MinhaEmpresa/ProntoQuandoMinhaEmpresaTests.cs` — spec FR-021, SC-001
  
- [X] T024 [P] Fluxos para o front:
  
  - `docs/front/09-minha-empresa-gestao-de-acessos.md` fechado (rotas, headers, corpos, paginação, estados, erros por rota, regras do Gerente, próprio acesso);
  - `04` e `05` (convite e senha provisória também pela "Minha empresa");
  - `00`, `10`, `13`, `14` ("até a 005" → "até o painel do staff ter login", Q1);
  - índice `docs/front/README.md` (status do 09).
  — spec SC-005, research R9
- [X] T025 [P] `docs/padroes/README.md` (ator e `PoliticaAcessos`, política `MinhaEmpresa`) e `docs/processo/homologacao-render.md` (variáveis do `conta-web` com o escopo `backoffice.acessos`)
  
- [X] T026 Quickstart executado: build `-warnaserror`, `dotnet format --verify-no-changes`, `dotnet test` (suíte inteira)
  > 2026-12-06: `dotnet build -warnaserror` 0 avisos; `dotnet format --verify-no-changes` limpo; `dotnet test` **689 aprovados, 0 falhas** (65 novos da 005: 45 de integração, 20 unitários). Na primeira rodada da suíte inteira, dois vermelhos: o teste do contrato do staff da 003 pegava as rotas novas (filtro por `/acessos`) e a ordem das unidades criadas no mesmo instante; corrigidos (revisao.md).
- [X] T027 G5: revisão em `specs/005-gestao-de-acessos-minha-empresa/revisao.md` (padrões, spec, segurança, testes, contrato); achados bloqueantes resolvidos
  > [revisao.md](revisao.md): padrões, spec, segurança, testes e contrato; 3 achados corrigidos, 2 registrados. Nenhum bloqueante.

---

## Dependências

- Phase 1 → Phase 2 → histórias. US1 primeiro (cria o controller e a lista); US2, US3 e US5 dependem de US1; US4 só da Phase 2.
- T022 e T023 depois de todas as rotas. T026–T027 por último.

## Paralelismo

- Testes `[P]` de cada fase podem ser escritos juntos.
- T024–T025 (documentação) em paralelo com a Phase 8 de testes.

## Estratégia

MVP = Phase 1 + 2 + US1 + US2 + US3 (é o "Pronto quando" com isolamento). US4 e US5 completam a área.

# Sessão e token por produto — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** cada produto pode ter um perfil de tempos de sessão (definido pelo staff), e o token e o refresh token seguem o perfil do produto do cliente, com CRM e Bot iguais a hoje.

**Architecture:** `ProdutoTarsys` ganha cinco colunas anuláveis (o perfil), expostas como o record de domínio `PerfilSessao`. O `ICatalogoProdutos` devolve o perfil; `ParametrosAuth` aplica "campo do perfil, senão parâmetro de hoje"; o `EmitirToken` resolve o produto do cliente antes de conferir ocioso e máximo. O staff grava o perfil por `PUT /api/v1/produtos/{codigo}/sessao`.

**Tech Stack:** .NET 10, ASP.NET Core Controllers, EF Core (Npgsql), OpenIddict, xUnit v3 + AwesomeAssertions + NSubstitute, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-22-sessao-por-produto-design.md`

## Global Constraints

- Teto técnico, igual para todos os produtos e para os dois cargos: `TokenAcessoMinutos` 5–15; `ColaboradorOciosoMinutos` e `PrivilegiadaOciosoMinutos` 5–10080; `ColaboradorMaximoHoras` e `PrivilegiadaMaximoHoras` 1–720.
- Campo `null` herda o valor de hoje (parâmetro da empresa, senão o padrão do Sistema). Produto sem perfil = comportamento atual, sem configuração nova.
- Precedência: campo do perfil do produto preenchido vence o valor da empresa e o do Sistema.
- Ocioso efetivo de cada cargo ≤ máximo efetivo (minutos ≤ horas × 60), conferido ao gravar, com os herdados lidos do padrão do Sistema.
- Erros: faixa ou ocioso > máximo → 400 (`Error.Validacao`, chaves em camelCase como os campos do corpo); produto não licenciável → 422 (`Error.Codigos.RegraNegocio`); produto inexistente → 404.
- Clientes sem produto (`backoffice-web`, `conta-web`), o token de serviço (`EmitirTokenServico`) e a sessão do cookie (`ObterSessao`) não usam perfil.
- Sem cache: a mudança vale na próxima emissão ou renovação.
- Clean Architecture com CQRS manual (`ICommand`/`ICommandHandler`, `IDispatcher`, `Result<T>`); o domínio não depende de Application. Nenhum pacote NuGet novo.
- Migrations com `dotnet ef migrations add`, revisadas: só `AddColumn` anulável; o `Down` desfaz.
- Commits em Conventional Commits, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Nunca `git stash`, `checkout`, `reset` nem `add -A`.

## Review Focus

1. Perfil com só o ocioso preenchido acima do máximo herdado (ex.: ocioso 10080, máximo `null` → 12 h do Sistema) é recusado com 400, não gravado (Task 3).
2. Gravar o perfil todo `null` volta o produto aos valores de hoje (Task 2 e Task 3).
3. Token de suporte num produto com perfil longo continua limitado ao fim previsto da sessão de suporte (Task 2).
4. Valores 0 ou negativos são recusados pela faixa, campo a campo (Task 1).
5. `PUT` de perfil em BACKOFFICE devolve 422 e em código inexistente devolve 404 (Task 3).

---

### Task 1: Perfil de sessão no domínio e no banco

**Files:**
- Create: `src/Tarsys.Backoffice.Domain/Gestao/Licencas/PerfilSessao.cs`
- Modify: `src/Tarsys.Backoffice.Domain/Gestao/Licencas/ProdutoTarsys.cs`
- Modify: `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/Configurations/EmpresasConfiguration.cs` (`ProdutoTarsysConfiguration`)
- Create: migration `AdicionarPerfilSessaoProduto` em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/Migrations/`
- Test: `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/ProdutoTarsysTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record PerfilSessao(int? TokenAcessoMinutos, int? ColaboradorOciosoMinutos, int? ColaboradorMaximoHoras, int? PrivilegiadaOciosoMinutos, int? PrivilegiadaMaximoHoras)` com `public static readonly PerfilSessao Vazio` (tudo `null`).
  - `ProdutoTarsys.Sessao` (`PerfilSessao`, só leitura, montado das cinco propriedades privadas mapeadas; `builder.Ignore(x => x.Sessao)`).
  - `Result<Unit> ProdutoTarsys.DefinirSessao(PerfilSessao perfil)`: 422 (`RegraNegocio`) se não licenciável; 400 (`Error.Validacao`) com uma chave por campo fora do teto (`tokenAcessoMinutos`, `colaboradorOciosoMinutos`, `colaboradorMaximoHoras`, `privilegiadaOciosoMinutos`, `privilegiadaMaximoHoras`). Não confere ocioso × máximo (isso precisa do Sistema, Task 3).

- [ ] **Step 1: Testes que falham** em `ProdutoTarsysTests`:
  - `DefinirSessao_DentroDoTeto_GravaOPerfil`: produto criado por `Criar`, perfil `(15, 10080, 720, 10080, 720)` → sucesso e `Sessao` igual ao perfil.
  - `DefinirSessao_Vazio_VoltaAHerdar`: depois de um perfil, `DefinirSessao(PerfilSessao.Vazio)` → `Sessao == PerfilSessao.Vazio`.
  - `DefinirSessao_ForaDoTeto_RecusaCampoACampo` (Theory): `(4,…)`→`tokenAcessoMinutos`, `(16,…)`, `ociosoMinutos 4` e `10081`, `maximoHoras 0` e `721`, e `0`/`-1` num campo → erro `Validacao` com a chave do campo.
  - `DefinirSessao_ProdutoNaoLicenciavel_RegraNegocio`: `new ProdutoTarsys("BACKOFFICE", "Backoffice", false, "BACKOFFICE.")` → `Error.Codigos.RegraNegocio`.
  - `ProdutoNovo_NasceSemPerfil`: `Criar(...).Value.Sessao == PerfilSessao.Vazio`.
- [ ] **Step 2: Rodar e ver falhar:** `dotnet test tests/Tarsys.Backoffice.UnitTests --filter "FullyQualifiedName~ProdutoTarsysTests"` (não compila).
- [ ] **Step 3: Implementar** `PerfilSessao`, as cinco propriedades `int?` privadas em `ProdutoTarsys`, `Sessao` e `DefinirSessao`; os tetos como constantes públicas em `PerfilSessao` (`TokenMinimo = 5`, `TokenMaximo = 15`, `OciosoMinimo = 5`, `OciosoMaximo = 10080`, `MaximoMinimo = 1`, `MaximoMaximo = 720`).
- [ ] **Step 4: Rodar e ver passar** com o mesmo filtro.
- [ ] **Step 5: Mapear e migrar.** As cinco colunas anuláveis no `ProdutoTarsysConfiguration` (nomes iguais às propriedades), depois:
  `dotnet ef migrations add AdicionarPerfilSessaoProduto --project src/Tarsys.Backoffice.Infrastructure --startup-project src/Tarsys.Backoffice.Api --context GestaoDbContext --output-dir Persistence/Gestao/Migrations`
  Revisar: só cinco `AddColumn` anuláveis em `gestao."ProdutoTarsys"` e o `Down` com os `DropColumn`. Depois `dotnet build -warnaserror` sem avisos.
- [ ] **Step 6: Commit** `feat(produtos): perfil de sessão no produto`.

### Task 2: Emissão do token segue o perfil do produto

**Files:**
- Modify: `src/Tarsys.Backoffice.Application/Contratos/ICatalogoProdutos.cs` (`ProdutoCatalogo`)
- Modify: `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/CatalogoProdutos.cs` (`Projetar`)
- Modify: `src/Tarsys.Backoffice.Application/Identidade/Features/Oidc/EmitirToken.cs` (`ParametrosAuth`, `EmitirTokenHandler`, `SuporteAsync`)
- Modify: `src/Tarsys.Backoffice.Application/Identidade/Features/Autenticacao/ObterSessao.cs` (só a nova assinatura, com perfil `null`)
- Modify: `tests/Tarsys.Backoffice.UnitTests/Application/Gestao/CatalogoDeTeste.cs`
- Test: `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/EmitirTokenHandlerTests.cs`, `EmitirTokenSuporteTests.cs`

**Interfaces:**
- Consumes: `PerfilSessao`, `ProdutoTarsys.Sessao` (Task 1).
- Produces:
  - `public sealed record ProdutoCatalogo(string Codigo, string Nome, bool Licenciavel, string PrefixoModulo, PerfilSessao? Sessao = null)`; `CatalogoProdutos` preenche `Sessao` sempre (com `Vazio` quando não há perfil).
  - `ParametrosAuth.TemposAsync(IParametros parametros, Cargo cargo, Guid empresaId, PerfilSessao? perfil, CancellationToken ct)` → `(TimeSpan Ocioso, TimeSpan Maximo)`: campo do perfil do cargo, senão o parâmetro como hoje.
  - `ParametrosAuth.TokenAcessoAsync(IParametros parametros, Guid empresaId, PerfilSessao? perfil, CancellationToken ct)` → `TimeSpan`.
- Ordem no handler: o perfil vem de `clientes.ProdutoDoFront(query.ClienteId)` + `catalogo.ObterAsync` **antes** do `sessao.Ativa(...)`; as demais conferências e a ordem dos erros (401 antes de 403) ficam como hoje. O caminho de suporte usa o mesmo perfil para ocioso, máximo e token, e continua limitado por `restante`.

- [ ] **Step 1: Testes que falham.** No `CatalogoDeTeste`, acrescentar `new("CAMPO", "Campo", true, "CAMPO.", new PerfilSessao(null, 10080, 720, null, null))` e, no `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/ClientesDeTeste.cs`, `"campo-web" => "CAMPO"` em `ProdutoDoFront`. O `Preparar` do teste passa `["CRM", "TARSYSBOT"]` como produtos de cliente ao `Acesso.Criar`: incluir `"CAMPO"` nessa lista. Testes em `EmitirTokenHandlerTests`:
  - `Campo_ColaboradorComPerfil_RefreshEhOOciosoDoProduto`: colaborador com `["CAMPO"]` e licença `CAMPO` → `ValidadeRefreshToken == TimeSpan.FromDays(7)` e `ValidadeAccessToken == 10 min` (token herdado).
  - `Campo_ParadoUmDia_AindaRenova`: adiantar o relógio 25 h → sucesso (no CRM seria 401).
  - `Campo_PassouDosTrintaDias_NaoAutorizado`: renovando a cada 6 dias até passar de 720 h → `NaoAutorizado`.
  - `Crm_SemPerfil_ValoresDeHoje`: o existente `Validades_DoRefreshEhOOciosoDoCargo` continua 120 min (não mudar).
  - `Campo_PrivilegiadoSemPerfilDoCargo_HerdaOsTemposDeHoje`: Administrador em `campo-web` → refresh 30 min.
  - Em `EmitirTokenSuporteTests`: `Suporte_ProdutoComPerfilLongo_RefreshNaoPassaDoFimDoSuporte`: sessão de suporte em `CAMPO` com 60 min restantes → `ValidadeRefreshToken <= 60 min`.
- [ ] **Step 2: Rodar e ver falhar:** `dotnet test tests/Tarsys.Backoffice.UnitTests --filter "FullyQualifiedName~EmitirToken"`.
- [ ] **Step 3: Implementar** a projeção do perfil, as duas funções de `ParametrosAuth` e o uso no handler (normal e suporte); `ObterSessao` passa `null`.
- [ ] **Step 4: Rodar e ver passar:** `dotnet test tests/Tarsys.Backoffice.UnitTests` inteiro (os construtores de `ProdutoCatalogo` existentes seguem compilando pelo parâmetro opcional).
- [ ] **Step 5: Integração do catálogo:** `dotnet test tests/Tarsys.Backoffice.IntegrationTests --filter "FullyQualifiedName~CatalogoProdutosTests|FullyQualifiedName~ContratoCatalogoProdutosTests|FullyQualifiedName~Oidc"`. Se o contrato do `GET /api/v1/produtos` comparar campos, acrescentar `sessao` ao esperado.
- [ ] **Step 6: Commit** `feat(identidade): token e refresh seguem o perfil de sessão do produto`.

### Task 3: API do staff para o perfil

**Files:**
- Modify: `src/Tarsys.Backoffice.Application/Gestao/Features/Produtos/Produtos.cs`
- Modify: `src/Tarsys.Backoffice.Api/Controllers/Gestao/StaffProdutosController.cs`
- Modify: `docs/contratos/produtos-api.openapi.yaml`
- Test: `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ProdutosApiTests.cs`

**Interfaces:**
- Consumes: `ProdutoTarsys.DefinirSessao`, `PerfilSessao` (Task 1); `ParametrosAuth` chaves (Task 2); `IProdutoRepositorio.ObterParaEditarAsync`; `IParametros.ObterAsync<int>(chave, null, ct)` para o padrão do Sistema.
- Produces:
  - `public sealed record DefinirSessaoProdutoCommand(string Codigo, PerfilSessao Perfil) : ICommand<Unit>` e `DefinirSessaoProdutoHandler(IProdutoRepositorio repositorio, IParametros parametros)`: 404 se não existe; chama `DefinirSessao`; depois confere, para cada cargo, `ocioso efetivo <= maximo efetivo × 60` (efetivo = campo ?? padrão do Sistema) e devolve 400 com a chave `colaboradorOciosoMinutos` ou `privilegiadaOciosoMinutos` (mensagem: "O ocioso não pode passar do máximo da sessão."). Gravação pelo mesmo caminho do `RenomearProdutoHandler` (entidade rastreada).
  - `PUT api/v1/produtos/{codigo}/sessao` com `DefinirSessaoProdutoRequest(int? TokenAcessoMinutos, int? ColaboradorOciosoMinutos, int? ColaboradorMaximoHoras, int? PrivilegiadaOciosoMinutos, int? PrivilegiadaMaximoHoras)` → 204 (`ToNoContent`). O `GET api/v1/produtos` já devolve `sessao` (Task 2).

- [ ] **Step 1: Testes que falham** em `ProdutosApiTests` (produto criado com código aleatório, como os testes existentes):
  - `DefinirSessao_Valida_204EGetDevolveOPerfil`: `{ colaboradorOciosoMinutos = 10080, colaboradorMaximoHoras = 720 }` → 204; o produto no `GET` tem `sessao.colaboradorOciosoMinutos == 10080`, `sessao.colaboradorMaximoHoras == 720` e `sessao.tokenAcessoMinutos` nulo.
  - `DefinirSessao_TudoNulo_VoltaAHerdar`: depois de um perfil, `PUT {}` → 204 e todos os campos de `sessao` nulos.
  - `DefinirSessao_OciosoAcimaDoMaximoHerdado_400`: `{ colaboradorOciosoMinutos = 10080 }` (máximo herdado de 12 h) → 400 com `errors.colaboradorOciosoMinutos`; o `GET` mostra o perfil anterior.
  - `DefinirSessao_ForaDoTeto_400`: `{ colaboradorMaximoHoras = 721 }` → 400 com `errors.colaboradorMaximoHoras`.
  - `DefinirSessao_Backoffice_422` e `DefinirSessao_ProdutoInexistente_404`.
  - `DefinirSessao_SemChaveStaff_401`: seguir o teste de 401 existente na classe.
- [ ] **Step 2: Rodar e ver falhar:** `dotnet test tests/Tarsys.Backoffice.IntegrationTests --filter "FullyQualifiedName~ProdutosApiTests"`.
- [ ] **Step 3: Implementar** command, handler, request e rota; documentar `PUT /api/v1/produtos/{codigo}/sessao` e o objeto `sessao` do `GET` no `produtos-api.openapi.yaml` (faixas da Global Constraints, `null` herda).
- [ ] **Step 4: Rodar e ver passar** com o mesmo filtro.
- [ ] **Step 5: Commit** `feat(produtos): staff define o perfil de sessão do produto`.

### Task 4: Pronto quando de ponta a ponta e documentação

**Files:**
- Create: `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ProdutoAgro.cs` (apoio)
- Modify: `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ProntoQuandoCatalogoTests.cs`
- Create: `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ProntoQuandoSessaoTests.cs`
- Modify: `docs/contratos/token.md`, `docs/front/07-renovacao-do-token-e-sessao.md`, `docs/produto/visao-e-arquitetura.md` (§7.5), `docs/produto/roadmap-features.md` (011)

**Interfaces:**
- Consumes: `PUT /api/v1/produtos/{codigo}/sessao` (Task 3); `CenarioPlanos`, `ClienteOidc`, `RelogioDeTeste` e o padrão `ComRelogio()` de `Oidc/SessaoTests.cs`; os clientes `agro-web`/`agro-api` já configurados na `BackofficeFactory`.
- Produces: `internal static class ProdutoAgro { Task GarantirAsync(HttpClient staff) }` — cria `AGRO` (prefixo `AGRO.`) e o módulo `AGRO.CORE`, aceitando 201 ou 409, porque os dois testes que usam `AGRO` dividem o banco e a ordem não é garantida.

- [ ] **Step 1: Apoio e ajuste.** Criar `ProdutoAgro.GarantirAsync` e trocar os dois `PostAsJsonAsync` de produto e módulo do `ProntoQuandoCatalogoTests` por ele (o resto do teste não muda).
- [ ] **Step 2: Teste que falha** `ProntoQuandoSessaoTests.MesmoLogin_CrmDozeHorasEAgroComOPerfil`:
  - Com `ComRelogio()`: `ProdutoAgro.GarantirAsync`, `PUT /api/v1/produtos/AGRO/sessao { colaboradorOciosoMinutos = 10080, colaboradorMaximoHoras = 720 }` → 204; plano, empresa com licença de `CRM` e `AGRO` e um colaborador com os dois produtos.
  - Mesmo navegador: login em `crm-web` e em `agro-web`.
  - Adiantar 25 h: renovação do `agro-web` → 200; renovação do `crm-web` → 400 (passou do ocioso de 120 min).
  - Ao fim, `PUT /api/v1/produtos/AGRO/sessao {}` para não afetar o outro teste do AGRO.
- [ ] **Step 3: Rodar e ver passar:** `dotnet test tests/Tarsys.Backoffice.IntegrationTests --filter "FullyQualifiedName~ProntoQuando"`.
- [ ] **Step 4: Documentação.**
  - `token.md`: a validade do token e do refresh segue o perfil do produto (`aud`) e o cargo, com herança dos parâmetros; o token de serviço não muda; app com fila offline renova ao sincronizar.
  - Fluxo 07 do front: o mesmo, do ponto de vista do front.
  - Visão §7.5: trocar a pendência de 21/12 por um parágrafo curto sobre o perfil por produto e o teto (7 dias de ocioso, 30 de máximo).
  - Roadmap: 011 = Feita (dezembro); o `[Builder]` vira a decisão (perfil no produto, não escopo nem plano).
- [ ] **Step 5: Verificação final:** `dotnet build -warnaserror` e `dotnet test` (Docker ligado para a integração).
- [ ] **Step 6: Commit** `test(sessao): pronto quando da sessão por produto e documentação`.

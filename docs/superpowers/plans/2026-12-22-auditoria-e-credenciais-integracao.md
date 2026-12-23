# Consulta de auditoria e credenciais de integração Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** O staff consulta a auditoria (paginada, com filtros e detalhe) e cria, lista, revoga e troca o segredo de credenciais `client_credentials` por empresa e produto, que emitem token com `tenant_id` e `aud` do produto chamado.

**Architecture:** A credencial é um cliente do OpenIddict gravado no banco (o OpenIddict guarda o hash e confere o segredo) mais um agregado `CredencialIntegracao` no módulo Identidade, que liga o cliente a empresa e produto. Criar, revogar e trocar o segredo são commands na transação única do request (`UnidadeDeTrabalho`), que já inclui o contexto do OpenIddict. A auditoria passa a gravar a empresa afetada. A consulta lê `comum.Auditoria` por uma porta de leitura.

**Tech Stack:** .NET 10, ASP.NET Core Controllers, EF Core (Npgsql), OpenIddict, FluentValidation, CQRS manual (`ICommand`/`IQuery`/`IDispatcher`, `Result<T>`), xUnit v3 + AwesomeAssertions + NSubstitute, Testcontainers (Docker Desktop precisa estar de pé nos testes de integração).

**Spec:** `docs/superpowers/specs/2026-12-22-auditoria-e-credenciais-integracao-design.md`

## Global Constraints

- Branch `009-auditoria-e-credenciais-integracao`. Commits em Conventional Commits, terminando com `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.
- Nenhum pacote NuGet novo.
- Application não referencia OpenIddict, EF Core, Infrastructure nem Api (ArchitectureTests). O que precisa do OpenIddict é porta em Application e adaptador na Infrastructure.
- Controllers só despacham pelo `IDispatcher`, não tocam Domain nem Infrastructure, e levam `[AdministrativeAccess]`.
- Identidade não usa tipos do Domain de Gestão (Art. III): empresa e produto vêm por `IGestaoConsulta` e `ICatalogoProdutos`.
- Erros esperados são `Result` com `Error.Validacao` (400), `Error.Codigos.RegraNegocio` (422), `Error.Codigos.NaoEncontrado` (404). Handler de command não chama `SaveChanges`.
- O segredo nunca vai a log, auditoria, listagem ou banco em texto puro (só o hash do OpenIddict).
- Escopo do token da credencial: `<código do produto em minúsculas>.integracao` (ex.: `tarsysbot.integracao`). `client_id`: `int-<produto em minúsculas>-<12 hex aleatórios>`. Segredo: 32 bytes aleatórios em base64url.
- Descrição da credencial: 3 a 150 caracteres. Produto da credencial: licenciável do catálogo (não `BACKOFFICE`).
- Validade do token = `auth.tokenAcesso.minutos` do Sistema (`ParametrosAuth.TokenAcessoMinutos`), sem refresh token.
- Lista da auditoria: `tamanho` padrão 50, máximo 100; `pagina` a partir de 1; ordem `OcorreuEm` decrescente; sem antes/depois na lista.
- Docs em pt-BR. Mensagens de erro em pt-BR.

## Review Focus

1. **Segredo vazando:** a resposta de criar e de trocar tem o segredo; a listagem, a auditoria (`Depois`) e os logs nunca. Teste: lista e registros da auditoria da criação não contêm o segredo.
2. **Falha no meio de criar:** se a gravação falha depois de cadastrar o cliente no OpenIddict, não sobra cliente que emite token. Teste de rollback.
3. **Revogar ou trocar o segredo na outra empresa:** `empresaId` da rota que não é o dono da credencial dá 404, sem tocar nada.
4. **Revogar duas vezes e trocar o segredo de credencial revogada:** 204 sem efeito e 422.
5. **Filtros da auditoria inválidos:** `ate` antes de `de`, `entidadeId` sem `entidade`, `tamanho` 0 ou 101 → 400.

---

### Task 1: Auditoria grava a empresa afetada

**Files:**
- Modify: `src/Tarsys.Backoffice.Application/Abstractions/Cqrs.cs` (`IAuditoria`)
- Modify: `src/Tarsys.Backoffice.Infrastructure/Persistence/Comum/Auditoria.cs`
- Modify: `src/Tarsys.Backoffice.Infrastructure/Persistence/Interceptors/AuditoriaInterceptor.cs`
- Modify: `src/Tarsys.Backoffice.Application/Gestao/Features/Licencas/ReprovisionarProduto.cs:48`
- Test: `tests/Tarsys.Backoffice.UnitTests/` (teste do interceptor, no arquivo que já existir para ele; senão `Infrastructure/AuditoriaInterceptorEmpresaTests.cs`), `tests/Tarsys.Backoffice.IntegrationTests/` (o teste de auditoria explícita existente, que cobre `ReprovisionarProduto`)

**Interfaces:**
- Produces: `void Registrar(string entidade, string entidadeId, string acao, object? detalhe, Guid? empresaId = null)` em `IAuditoria`. `empresaId` nulo = empresa de quem fez (comportamento de hoje).

- [ ] **Step 1: Write the failing tests**
  - Unit do interceptor (`CriarRegistros`), com um contexto em memória ou o contexto de teste que o arquivo atual já usa, para três casos:
    - entidade com propriedade `EmpresaId` (ex.: `Acesso` de empresa B, usuário atual de empresa A) → `RegistroAuditoria.EmpresaId == B`;
    - a própria entidade `Empresa` → `EmpresaId == empresa.Id`;
    - entidade sem empresa (ex.: `ProdutoTarsys`) → `EmpresaId == usuario.EmpresaId`.
  - Integração: o teste que reprovisiona uma licença passa a esperar que a linha de auditoria `Gestao.Licenca` / `Reprovisionar` tenha `EmpresaId` da empresa cliente (não nula, não a da Tarsys).

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Tarsys.Backoffice.UnitTests --filter "FullyQualifiedName~Auditoria" ` e o teste de integração do reprovisionamento.
Expected: FAIL (empresa é a de quem fez).

- [ ] **Step 3: Implement**
  - `IAuditoria.Registrar` ganha `Guid? empresaId = null`; `Auditoria.Registrar` grava `EmpresaId = empresaId ?? usuario.EmpresaId`.
  - `AuditoriaInterceptor.CriarRegistros`: `EmpresaId` = (se a entidade é `Empresa`: o `Id`; senão, se a entrada tem a propriedade `EmpresaId` não nula: esse valor; senão `usuario.EmpresaId`). Leia pelo metadado do EF (`e.Metadata.FindProperty("EmpresaId")`), sem reflexão no tipo.
  - `ReprovisionarProduto` passa `empresaId: licenca.EmpresaId` (a empresa da licença) na chamada de `Registrar`. `ReenvioOutbox` não muda.

- [ ] **Step 4: Run to verify they pass** e rode `dotnet test tests/Tarsys.Backoffice.UnitTests` inteiro (outros testes de auditoria podem assumir a empresa antiga; ajuste o que for coerente com a regra nova).
Expected: PASS.

- [ ] **Step 5: Commit** — `feat(auditoria): registro com a empresa afetada`

---

### Task 2: Consulta de auditoria do staff

**Files:**
- Create: `src/Tarsys.Backoffice.Application/Comum/Auditoria/ConsultaAuditoria.cs` (queries, validators, handlers, DTOs, porta `IConsultasAuditoria`)
- Create: `src/Tarsys.Backoffice.Infrastructure/Persistence/Comum/ConsultasAuditoria.cs` (adaptador sobre `ComumDbContext`, `AsNoTracking`, projeção)
- Create: `src/Tarsys.Backoffice.Api/Controllers/Comum/StaffAuditoriaController.cs`
- Modify: `src/Tarsys.Backoffice.Infrastructure/DependencyInjection.cs` (registrar a porta)
- Create: `docs/contratos/auditoria-api.openapi.yaml`
- Create: `tests/Tarsys.Backoffice.IntegrationTests/Auditoria/AuditoriaApiTests.cs`
- Test: `tests/Tarsys.Backoffice.UnitTests/Application/Comum/ConsultaAuditoriaTests.cs` (validators)
- Modify: `tests/Tarsys.Backoffice.IntegrationTests/Contratos/` (novo `ContratoAuditoriaTests.cs`, igual ao `ContratoCatalogoProdutosTests`)

**Interfaces:**
- Produces:
  - `ListarAuditoriaQuery(Guid? EmpresaId, string? Entidade, string? EntidadeId, Guid? UsuarioId, DateTimeOffset? De, DateTimeOffset? Ate, int Pagina = 1, int Tamanho = 50) : IQuery<PaginaDto<AuditoriaItemDto>>`
  - `ObterAuditoriaQuery(Guid Id) : IQuery<AuditoriaDetalheDto>`
  - `AuditoriaItemDto(Guid Id, DateTimeOffset OcorreuEm, Guid? EmpresaId, Guid? UsuarioId, string UsuarioNome, string Entidade, string EntidadeId, string Acao, string CorrelationId)`
  - `AuditoriaDetalheDto` = o item mais `string? Antes, string? Depois, string? Ator` (JSON como texto).
  - `IConsultasAuditoria { Task<PaginaDto<AuditoriaItemDto>> ListarAsync(ListarAuditoriaQuery q, CancellationToken ct); Task<AuditoriaDetalheDto?> ObterAsync(Guid id, CancellationToken ct); }`
  - Rotas: `GET api/v1/auditoria` e `GET api/v1/auditoria/{id:guid}`, `[AdministrativeAccess]`. Reaproveite `PaginaDto<T>` (`Application/Gestao/Features/Consultas/Consultas.cs`); se a Application de Gestão não pode ser referenciada de `Comum`, mova só esse record para um lugar comum seguindo o precedente de `ListarFalhasOutboxQuery`.

- [ ] **Step 1: Write the failing tests**
  - Unit (validator): `ate < de` → inválido; `entidadeId` sem `entidade` → inválido; `tamanho` 0 e 101 → inválido; `pagina` 0 → inválido; consulta mínima (tudo nulo) → válida.
  - Integração (`AuditoriaApiTests`), com o staff de `EmpresasTests.ClienteStaff(factory)`:
    - cria uma empresa pela API e lista `?empresaId=<ela>&entidade=Gestao.Empresa`: acha o `Criado`, ordem decrescente, sem `antes`/`depois` no item;
    - filtra por `usuarioId` do staff, por `de`/`ate` (fora do intervalo → vazio) e pagina com `tamanho=1` (`total` correto, segunda página diferente);
    - `GET /api/v1/auditoria/{id}` devolve `antes`/`depois`; id inexistente → 404;
    - filtros inválidos → 400; sem token de staff → 401/403 (o padrão dos outros testes de staff).
  - Contrato: o OpenAPI gerado tem exatamente as duas operações de `auditoria-api.openapi.yaml`.

- [ ] **Step 2: Run to verify they fail** — `dotnet test tests/Tarsys.Backoffice.UnitTests --filter "FullyQualifiedName~ConsultaAuditoria"`. Expected: FAIL (tipos inexistentes).

- [ ] **Step 3: Implement** as queries, validators (FluentValidation, mensagens em pt-BR), handlers e o adaptador. A query usa `AsNoTracking`, filtros aplicados só quando informados, ordena por `OcorreuEm` decrescente e `Id` decrescente, e projeta para o DTO sem carregar `Antes`/`Depois` na lista. Controller no molde do `StaffOutboxController`. Escreva o contrato OpenAPI no molde do `produtos-api.openapi.yaml`, com a observação de que antes da 009 a empresa do registro é a de quem fez.

- [ ] **Step 4: Run to verify they pass** — os testes acima. Rode também `dotnet test tests/Tarsys.Backoffice.ArchitectureTests`. Expected: PASS.

- [ ] **Step 5: Commit** — `feat(auditoria): consulta paginada e detalhe para o staff`

---

### Task 3: Credencial de integração (domínio, persistência, API do staff)

**Files:**
- Create: `src/Tarsys.Backoffice.Domain/Identidade/Integracao/CredencialIntegracao.cs`
- Modify: `src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/Configurations/IdentidadeConfiguration.cs` (mapeamento, `.SemAuditoria()`, índice único em `ClientId`, índice por `EmpresaId`)
- Modify: `src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/IdentidadeDbContext.cs` (`DbSet`)
- Create: migration do `IdentidadeDbContext` (gerar com Infrastructure como projeto de partida, como na 011)
- Create: `src/Tarsys.Backoffice.Application/Identidade/Features/Integracao/CredenciaisIntegracao.cs` (commands, query, validators, handlers, DTOs, portas `ICredenciaisIntegracaoRepositorio` e `IClientesIntegracao`)
- Create: `src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/CredenciaisIntegracaoRepositorio.cs` e `ClientesIntegracaoOidc.cs` (adaptador sobre `IOpenIddictApplicationManager` e `IOpenIddictScopeManager`)
- Modify: `src/Tarsys.Backoffice.Infrastructure/DependencyInjection.cs`
- Create: `src/Tarsys.Backoffice.Api/Controllers/Identidade/StaffCredenciaisIntegracaoController.cs`
- Create: `docs/contratos/credenciais-integracao-api.openapi.yaml` e `tests/Tarsys.Backoffice.IntegrationTests/Contratos/ContratoCredenciaisIntegracaoTests.cs`
- Test: `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/CredencialIntegracaoTests.cs`, `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/CredenciaisIntegracaoHandlerTests.cs`, `tests/Tarsys.Backoffice.IntegrationTests/Integracao/CredenciaisIntegracaoApiTests.cs`

**Interfaces:**
- Consumes: Task 1 (`IAuditoria.Registrar(..., empresaId)`), `IGestaoConsulta.ObterEmpresaAsync(Guid, ct) → EmpresaConsulta?(Id, Codigo, Nome, Ativa)`, `ICatalogoProdutos` (produto licenciável; veja `CatalogoProdutosExtensoes`).
- Produces:
  - Domínio: `CredencialIntegracao : Entity` com `EmpresaId`, `Produto`, `ClientId`, `Descricao`, `CriadaEm`, `CriadaPor`, `RevogadaEm?`, `RevogadaPor?`, `SegredoTrocadoEm?`; `static CredencialIntegracao Criar(Guid empresaId, string produto, string clientId, string descricao, Guid criadaPor, DateTimeOffset agora)`; `void Revogar(Guid por, DateTimeOffset agora)` (idempotente); `Result<Unit> TrocarSegredo(DateTimeOffset agora)` (422 se revogada); `bool Ativa`.
  - `IClientesIntegracao`: `Task CriarAsync(string clientId, string segredo, string escopo, CancellationToken ct)`, `Task TrocarSegredoAsync(string clientId, string segredo, CancellationToken ct)`, `Task RemoverAsync(string clientId, CancellationToken ct)`; `CriarAsync` cadastra o escopo `escopo` se não existir (a violação de unicidade conta como "já existe").
  - `ICredenciaisIntegracaoRepositorio`: `void Adicionar(CredencialIntegracao c)`, `Task<CredencialIntegracao?> ObterAsync(Guid empresaId, Guid id, CancellationToken ct)`, `Task<IReadOnlyList<CredencialIntegracao>> ListarAsync(Guid empresaId, CancellationToken ct)`, `Task<CredencialIntegracao?> ObterPorClientIdAsync(string clientId, CancellationToken ct)`.
  - Commands: `CriarCredencialIntegracaoCommand(Guid EmpresaId, string Produto, string Descricao) : ICommand<CredencialCriadaDto>` com `CredencialCriadaDto(Guid Id, string ClientId, string Segredo)`; `RevogarCredencialIntegracaoCommand(Guid EmpresaId, Guid Id) : ICommand<Unit>`; `TrocarSegredoCredencialCommand(Guid EmpresaId, Guid Id) : ICommand<SegredoDto>` com `SegredoDto(string Segredo)`; `ListarCredenciaisIntegracaoQuery(Guid EmpresaId) : IQuery<IReadOnlyList<CredencialIntegracaoDto>>` com `CredencialIntegracaoDto(Guid Id, string ClientId, string Produto, string Descricao, string Situacao, DateTimeOffset CriadaEm, DateTimeOffset? RevogadaEm, DateTimeOffset? SegredoTrocadoEm)`.
  - Rotas (`[AdministrativeAccess]`, base `api/v1/empresas/{empresaId:guid}/credenciais-integracao`): `POST` (201 com `CredencialCriadaDto`), `GET` (200), `POST {id}/revogar` (204), `POST {id}/trocar-segredo` (200).
  - Auditoria: entidade `CredencialIntegracao`, ações `Criado`, `Revogado`, `SegredoTrocado`, `empresaId` da credencial, detalhe com `produto`, `clientId` e `descricao`, nunca o segredo. Gerador do `client_id` e do segredo fica numa classe interna testável (`GeradorCredencial`).

- [ ] **Step 1: Write the failing tests**
  - Domínio: `Criar` guarda os campos e nasce `Ativa`; `Revogar` marca a data e o autor, e uma segunda chamada não muda a data; `TrocarSegredo` em credencial ativa marca `SegredoTrocadoEm`, e em revogada devolve erro 422.
  - Handlers (NSubstitute): criar com empresa inexistente → 404; produto inexistente ou não licenciável → 422; descrição de 2 e 151 caracteres → 400 (validator); sucesso devolve `ClientId` no formato `int-<produto>-<12 hex>` e segredo de 43 caracteres base64url, chama `IClientesIntegracao.CriarAsync` com o escopo `<produto em minúsculas>.integracao`, e chama `IAuditoria.Registrar("CredencialIntegracao", ..., "Criado", detalhe, empresaId)` com um detalhe que não contém o segredo; revogar credencial de outra empresa → 404 sem chamar o adaptador; revogar duas vezes → sucesso, `RemoverAsync` só na primeira; trocar o segredo de credencial revogada → 422.
  - Integração (`CredenciaisIntegracaoApiTests`): criar devolve 201 com o segredo; listar não tem o campo `segredo` e mostra `Ativa`; revogar → 204 e a listagem mostra `Revogada`; trocar o segredo → 200 com segredo diferente; rota com `empresaId` errada → 404; os registros de `comum.Auditoria` da criação e da revogação existem com a `EmpresaId` do cliente e o texto do segredo não aparece em nenhuma coluna; **rollback:** com um adaptador falso de repositório que falha ao gravar depois do `CriarAsync` (via `WithWebHostBuilder`), a criação responde erro e o cliente `int-*` não existe no OpenIddict (`IOpenIddictApplicationManager.FindByClientIdAsync` devolve nulo).
  - Contrato: o OpenAPI gerado tem exatamente as quatro operações de `credenciais-integracao-api.openapi.yaml`.

- [ ] **Step 2: Run to verify they fail** — `dotnet test tests/Tarsys.Backoffice.UnitTests --filter "FullyQualifiedName~CredencialIntegracao"`. Expected: FAIL (tipos inexistentes).

- [ ] **Step 3: Implement** o domínio (nenhuma dependência), o mapeamento e a migration (só a tabela nova, revisada à mão; tire os `UpdateData` espúrios se o EF gerar), os handlers, os adaptadores e o controller. O adaptador `ClientesIntegracaoOidc` cria o aplicativo como confidencial com as permissões `Endpoints.Token`, `GrantTypes.ClientCredentials` e `Scopes.<escopo>`, com o segredo em texto (o OpenIddict gera o hash), e `TrocarSegredoAsync` atualiza o segredo pelo mesmo caminho do `ClientesOidcConfigurados` (`UpdateAsync` com o descritor). Cadastro do escopo: `IOpenIddictScopeManager`, criando só se `FindByNameAsync` for nulo e engolindo a violação de unicidade como "já existe". Rotas de erro no controller como nos outros controllers do staff (`ToHttp`, `ToNoContent`, `Created`).

- [ ] **Step 4: Run to verify they pass** — os testes acima mais `dotnet test tests/Tarsys.Backoffice.ArchitectureTests`. Expected: PASS.

- [ ] **Step 5: Commit** — `feat(integracao): credenciais de integração por empresa e produto`

---

### Task 4: Token da credencial (tenant, audiência e escopo)

**Files:**
- Modify: `src/Tarsys.Backoffice.Application/Identidade/Features/Oidc/EmitirTokenServico.cs`
- Modify: `src/Tarsys.Backoffice.Api/Controllers/Identidade/OidcController.cs` (`TokenDeServicoAsync`)
- Modify: `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/EmitirTokenServicoHandlerTests.cs`
- Create: `tests/Tarsys.Backoffice.IntegrationTests/Integracao/TokenCredencialIntegracaoTests.cs`

**Interfaces:**
- Consumes: Task 3 (`ICredenciaisIntegracaoRepositorio.ObterPorClientIdAsync`), `IGestaoConsulta.ObterEmpresaAsync`.
- Produces: `DadosTokenServico` ganha `Guid? EmpresaId`; para credencial de integração: `Audiencia` = código do produto, `Escopos` = `[<produto minúsculo>.integracao]`, `EmpresaId` preenchido. O `EmitirTokenServicoHandler` passa a receber também `ICredenciaisIntegracaoRepositorio` e `IGestaoConsulta`. O `OidcController` põe `tenant_id` no token quando `EmpresaId` não é nulo. Cliente de configuração (`crm-api`, `bot-api`) não muda, nem o `unauthorized_client` dele.

Ordem no handler: cliente de configuração (como hoje) → senão credencial pelo `client_id` → senão `Proibido`. Empresa da credencial desativada ou inexistente → o controller devolve `invalid_client` (hoje devolve `unauthorized_client` para qualquer falha; a falha da credencial precisa distinguir pelo código do erro, por exemplo um `Error.Codigos.Proibido` com código próprio `Integracao.EmpresaInativa`, e o controller mapeia esse código para `Errors.InvalidClient`).

- [ ] **Step 1: Write the failing tests**
  - Unit: credencial ativa de empresa ativa → `DadosTokenServico("TARSYSBOT", ["tarsysbot.integracao"], 10 min, empresaId)`; empresa desativada → erro com o código `Integracao.EmpresaInativa`; `client_id` desconhecido → `Proibido` como hoje; `crm-api` segue devolvendo `BACKOFFICE` sem `EmpresaId`.
  - Integração (`TokenCredencialIntegracaoTests`), criando a credencial pela API do staff para uma empresa e o produto `CRM`/`AGRO` de teste:
    1. a troca (`POST /connect/token`, `client_credentials`) devolve token validado pelo JWKS com `tenant_id` = a empresa, `aud` = o produto, `scope` = `<produto>.integracao`, `sub` = o `client_id`, validade de 10 min e sem `refresh_token`;
    2. depois de revogar, a troca é recusada com `invalid_client`;
    3. depois de trocar o segredo, o antigo é recusado e o novo funciona;
    4. com a empresa desativada pela API do staff, a troca é recusada com `invalid_client`; ao reativar, volta a funcionar;
    5. pedir um escopo diferente do da credencial → 400 (`invalid_scope`);
    6. `crm-api` e `bot-api` seguem iguais (os testes de `ClientCredentialsTests` continuam passando sem mudança).

- [ ] **Step 2: Run to verify they fail** — `dotnet test tests/Tarsys.Backoffice.UnitTests --filter "FullyQualifiedName~EmitirTokenServico"`. Expected: FAIL.

- [ ] **Step 3: Implement** o handler e o `TokenDeServicoAsync` (claim `tenant_id` com destino `AccessToken`; o resto do método fica como está).

- [ ] **Step 4: Run to verify they pass** — os testes acima e `dotnet test tests/Tarsys.Backoffice.IntegrationTests --filter "FullyQualifiedName~ClientCredentials|FullyQualifiedName~TokenCredencialIntegracao"`. Expected: PASS. Se o OpenIddict recusar o `invalid_client` vindo do controller ou fizer cache do cliente apagado, registre o que aconteceu no relatório e trate (a recusa de credencial revogada vem do próprio OpenIddict e precisa valer na troca seguinte).

- [ ] **Step 5: Commit** — `feat(integracao): token de serviço com tenant e audiência do produto`

---

### Task 5: "Pronto quando", contrato e documentação

**Files:**
- Create: `tests/Tarsys.Backoffice.IntegrationTests/Integracao/ProntoQuandoIntegracaoTests.cs`
- Modify: `docs/contratos/token.md` (parágrafo do token de serviço; linha da tabela "Credencial de integração" sai de *(feature 009)* para **[Definido na 009]**, com o exemplo de claims)
- Create: `docs/front/21-staff-credenciais-integracao.md` e `docs/front/22-staff-auditoria.md` (no formato das telas 17 a 20) e a entrada de ambos em `docs/front/README.md`
- Modify: `docs/produto/roadmap-features.md` (009 "Feita (dezembro)" na tabela e na seção)
- Modify: `docs/produto/visao-e-arquitetura.md` (§7.4 e §8.3 só no que mudou)

**Interfaces:** Consumes Tasks 1–4.

- [ ] **Step 1: Write the failing test** — `ProntoQuandoIntegracaoTests.CredencialDoPiloto_TokenComTenantEAudiencia_RevogaERegistraNaAuditoria`: o staff cria a credencial do produto `TARSYSBOT`... (use o produto de teste licenciável que o `CenarioPlanos` já cria, `CRM` ou um novo com `ProdutoAgro`-style) para uma empresa; troca por token (tenant, `aud` e escopo conferem); revoga; a troca seguinte é recusada; a consulta `GET /api/v1/auditoria?empresaId=<empresa>&entidade=CredencialIntegracao` mostra `Criado` e `Revogado` feitos pelo staff (`usuarioId` do staff) e o detalhe de cada um não contém o segredo.

- [ ] **Step 2: Run to verify it fails** — `dotnet test tests/Tarsys.Backoffice.IntegrationTests --filter "FullyQualifiedName~ProntoQuandoIntegracao"`. Expected: FAIL até as Tasks 1–4 estarem feitas (passa se já estiverem; neste caso, o passo vira confirmar o PASS).

- [ ] **Step 3: Implement** os documentos. Telas do front no molde das existentes: rota, campos, estados, mensagens de erro e o aviso de que o segredo aparece uma vez e precisa ser copiado antes de fechar. A tela da auditoria avisa que, antes da 009, a empresa do registro é a de quem fez.

- [ ] **Step 4: Run to verify it passes** — suíte completa: `dotnet test Tarsys.Backoffice.sln` (Docker de pé) e `dotnet build -warnaserror`. Expected: tudo PASS, 0 avisos.

- [ ] **Step 5: Commit** — `docs(integracao): contrato, telas e pronto quando da 009`

# Catálogo de produtos dinâmico — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** cadastrar um produto novo (ex.: AGRO) e seus módulos passa a ser feito pela API do staff mais configuração, sem mudar regra no código.

**Architecture:**
- Uma porta `ICatalogoProdutos` (Application/Contratos), lida do banco a cada uso e sem cache, substitui as listas fixas `CRM`/`TARSYSBOT` e os mapas de prefixo.
- A tabela `ProdutoTarsys` ganha `PrefixoModulo`.
- Cada cliente OIDC declara o seu produto em `Oidc:Clientes:<id>:Produto`, e a Application lê isso pela porta `IClientesProduto`.
- "Produto de cliente" = `Licenciavel`. O `BACKOFFICE` continua só no seed.

**Tech Stack:** .NET 10, ASP.NET Core Controllers, EF Core (Npgsql), OpenIddict, FluentValidation, xUnit v3 + AwesomeAssertions, Testcontainers (`BackofficeFactory`).

**Spec:** [docs/superpowers/specs/2026-12-21-catalogo-produtos-dinamico-design.md](../specs/2026-12-21-catalogo-produtos-dinamico-design.md)

## Global Constraints

- CRM e Bot não mudam de comportamento. Os testes atuais passam e só podem mudar textos de mensagem de erro.
- Formato do código do produto: `^[A-Z][A-Z0-9_]{1,19}$`. Prefixo: `^[A-Z][A-Z0-9_]*\.$`, até 20 caracteres. Nome: obrigatório, até 100 caracteres, sem espaços nas pontas.
- O código e o prefixo do produto não mudam depois de criados. O código e o produto do módulo também não.
- Não existe exclusão de produto nem de módulo.
- A API só cria produto com `Licenciavel = true`. O `BACKOFFICE` tem `PrefixoModulo = "BACKOFFICE."` e nunca conta como produto de cliente.
- Sem cache do catálogo: toda consulta vai ao banco.
- As constantes `ProdutoTarsys.Crm`/`TarsysBot` só aparecem em seed, migrations e testes. Nenhuma regra pode usá-las. `ProdutoTarsys.Backoffice` pode continuar em regra.
- Mensagem padrão para produto desconhecido: `"Produto desconhecido."` (campo `produto`).
- Rota: `api/v1/produtos`, com `[AdministrativeAccess]`. **Desvio do desenho:** o desenho dizia `/api/v1/staff/produtos`, mas o precedente é `StaffPlanosController`, que já serve `GET api/v1/produtos/{produto}/modulos`.
- **Desvio do desenho:** `EnderecosSuporte.Validar` só perde a checagem de produto, e não vira um aviso. Ela roda na subida, sem acesso ao catálogo. Uma rota de suporte de produto inexistente é inofensiva, porque não é possível abrir sessão para ele.
- Migrations com `dotnet ef migrations add`, revisadas (só `AddColumn`/`UpdateData`/índice; o `Down` desfaz).
- Conventional Commits, escopo `produtos`. Cada commit termina com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. **Ambiente sem `Produto` nos clientes existentes:** depois do deploy, se `crm-web`/`bot-web`/`crm-api`/`bot-api` não tiverem `Produto`, o login do CRM e do Bot para. Esperado: um log de erro na subida, nomeando o cliente, e o passo no `homologacao-render.md`. Teste na Task 7.
2. **Parâmetro `BACKOFFICE.*`:** criar ou editar pela API continua recusado, e mudar o valor não avisa nenhum produto. Teste na Task 5.
3. **Produto criado e usado logo em seguida:** plano, licença e token funcionam sem reiniciar. É o que justifica não ter cache. Teste na Task 8.
4. **Módulo com prefixo de outro produto:** `POST /produtos/AGRO/modulos` com `CRM.X`, e produto `BACKOFFICE`, são recusados. Teste na Task 4.
5. **Código repetido em corrida:** o índice único do banco vira 409, e não 500. Teste na Task 3, criando duas vezes o mesmo código.

---

### Task 1: Domínio e migration — `ProdutoTarsys.PrefixoModulo` e fábricas

**Files:**
- Modify: `src/Tarsys.Backoffice.Domain/Gestao/Licencas/ProdutoTarsys.cs`
- Modify: `src/Tarsys.Backoffice.Domain/Gestao/Licencas/Modulo.cs` (a classe `Modulo`)
- Modify: `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/Configurations/EmpresasConfiguration.cs:86-93` (mapa e seed do `ProdutoTarsys`)
- Create: migration `AdicionarPrefixoProduto` em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/Migrations/`
- Test: `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/ProdutoTarsysTests.cs`, `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/ModuloTests.cs`

**Interfaces:**
- Produces:
  - `ProdutoTarsys.PrefixoModulo : string`
  - `static Result<ProdutoTarsys> ProdutoTarsys.Criar(string codigo, string nome, string prefixoModulo)`, sempre licenciável
  - `Result<Unit> ProdutoTarsys.Renomear(string nome)`
  - `static Result<Modulo> Modulo.Criar(ProdutoTarsys produto, string codigo, string nome, int ordem)`
  - `Result<Unit> Modulo.Editar(string nome, int ordem)`
  - Construtor `ProdutoTarsys(codigo, nome, licenciavel, prefixoModulo)`, só para o seed
  - Nome do índice: `ProdutoTarsysConfiguration.IndicePrefixo = "IX_ProdutoTarsys_PrefixoModulo"`

- [ ] **Step 1: Escrever os testes que falham**
  - `Criar_Valido_LicenciavelComPrefixo`: `Criar("AGRO","Tarsys Agro","AGRO.")` → sucesso, `Licenciavel` true, `PrefixoModulo` `"AGRO."`.
  - `Criar_FormatoInvalido_Recusa` (Theory): código `"agro"`, `"A"`, `"1AGRO"`, `"AGRO-X"`; prefixo `"AGRO"` (sem ponto), `"agro."`; nome `""` e 101 caracteres. Cada caso dá `Error.Codigos.Validacao`, com o campo `codigo`, `prefixoModulo` ou `nome`.
  - `Renomear_TiraEspacos`: `"  Agro  "` → `Nome == "Agro"`.
  - `ModuloCriar_ComPrefixoDoProduto`: `Modulo.Criar(agro,"AGRO.CORE","Núcleo",1)` → `Produto == "AGRO"`.
  - `ModuloCriar_PrefixoDeOutroProduto_Recusa`: código `"CRM.X"` no AGRO → erro no campo `codigo`.
  - `ModuloCriar_ProdutoNaoLicenciavel_Recusa`: produto do seed `BACKOFFICE` → `Error.Codigos.RegraNegocio`.
  - `ModuloEditar_OrdemMenorQueUm_Recusa`.

- [ ] **Step 2: Rodar e ver falhar**
  Run: `dotnet test tests/Tarsys.Backoffice.UnitTests --filter "FullyQualifiedName~ProdutoTarsysTests|FullyQualifiedName~ModuloTests"`
  Expected: falha de compilação (`Criar` não existe).

- [ ] **Step 3: Implementar as fábricas e `PrefixoModulo`**
  Regras conforme as Global Constraints. O módulo recebe código com o prefixo do produto e pelo menos um caractere depois dele, nome até 100 caracteres e `ordem >= 1`.

- [ ] **Step 4: Mapear e gerar a migration**
  - `PrefixoModulo`: `HasMaxLength(20)`, `IsRequired()`, índice único `IndicePrefixo`.
  - Seed: `BACKOFFICE.`, `CRM.`, `BOT.`.
  - Run: `dotnet ef migrations add AdicionarPrefixoProduto --project src/Tarsys.Backoffice.Infrastructure --startup-project src/Tarsys.Backoffice.Api --context GestaoDbContext --output-dir Persistence/Gestao/Migrations`
  - Revisar: o `Up` tem `AddColumn` com default `""`, depois 3 `UpdateData`, depois `CreateIndex`. O `Down` remove os dois.

- [ ] **Step 5: Rodar os testes**
  Run: o mesmo filtro do Step 2, e depois `dotnet build`.
  Expected: PASS e build sem warnings.

- [ ] **Step 6: Commit** `feat(produtos): prefixo de módulo e fábricas de produto e módulo`

---

### Task 2: Porta `ICatalogoProdutos`

**Files:**
- Create: `src/Tarsys.Backoffice.Application/Contratos/ICatalogoProdutos.cs`
- Create: `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/CatalogoProdutos.cs`
- Modify: `src/Tarsys.Backoffice.Infrastructure/DependencyInjection.cs` (registro scoped)
- Test: `tests/Tarsys.Backoffice.IntegrationTests/Produtos/CatalogoProdutosTests.cs`

**Interfaces:**
- Produces:

```csharp
namespace Tarsys.Backoffice.Application.Contratos;
public sealed record ProdutoCatalogo(string Codigo, string Nome, bool Licenciavel, string PrefixoModulo);
public interface ICatalogoProdutos
{
    Task<ProdutoCatalogo?> ObterAsync(string codigo, CancellationToken ct);
    Task<IReadOnlyList<ProdutoCatalogo>> ListarAsync(CancellationToken ct);          // ordenado por Codigo
    /// <summary>Produto licenciável cujo prefixo começa o módulo; nulo para BACKOFFICE.* e desconhecidos.</summary>
    Task<ProdutoCatalogo?> DoModuloAsync(string modulo, CancellationToken ct);
}
public static class CatalogoProdutosExtensoes
{
    /// <summary>Existe e é licenciável (produto de cliente).</summary>
    public static Task<bool> DeClienteAsync(this ICatalogoProdutos catalogo, string? codigo, CancellationToken ct);
    /// <summary>Existe (inclui BACKOFFICE).</summary>
    public static Task<bool> ExisteAsync(this ICatalogoProdutos catalogo, string? codigo, CancellationToken ct);
}
```

- [ ] **Step 1: Teste de integração que falha** `CatalogoProdutosTests`
  - `Listar_TrazOsTresDoSeed` → `BACKOFFICE`, `CRM`, `TARSYSBOT`, com os prefixos.
  - `DoModulo_CrmCore_DevolveCrm`.
  - `DoModulo_BackofficeAuth_Nulo`.
  - `DeCliente_Backoffice_Falso`, `DeCliente_Nulo_Falso`.
  - Resolver a porta por `factory.Services.CreateScope()`.
- [ ] **Step 2: Rodar e ver falhar** com `dotnet test tests/Tarsys.Backoffice.IntegrationTests --filter CatalogoProdutosTests` (não compila).
- [ ] **Step 3: Implementar** com `AsNoTracking`. `DoModuloAsync` lê os licenciáveis e compara com `StartsWith(prefixo, Ordinal)` em memória (a tabela é minúscula).
- [ ] **Step 4: Rodar** o filtro do Step 2. Expected: PASS.
- [ ] **Step 5: Commit** `feat(produtos): porta do catálogo de produtos`

---

### Task 3: API de produtos (criar, listar, renomear)

**Files:**
- Create: `src/Tarsys.Backoffice.Application/Gestao/Features/Produtos/Produtos.cs` (commands, query, validators e handlers, no padrão de `Planos.cs`)
- Create: `src/Tarsys.Backoffice.Application/Gestao/Produtos/IProdutoRepositorio.cs`, com a implementação em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/ProdutoRepositorio.cs`
- Create: `src/Tarsys.Backoffice.Api/Controllers/Gestao/StaffProdutosController.cs`
- Create: contrato `docs/contratos/produtos-api.openapi.yaml`, no formato de `planos-parametros-api.openapi.yaml`
- Test: `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ProdutosApiTests.cs`

**Interfaces:**
- Consumes: `ProdutoTarsys.Criar`/`Renomear` (Task 1) e `ICatalogoProdutos.ListarAsync` (Task 2).
- Produces:
  - `CriarProdutoCommand(string Codigo, string Nome, string PrefixoModulo) : ICommand<string>`, que devolve o código.
  - `RenomearProdutoCommand(string Codigo, string Nome) : ICommand<Unit>`.
  - `ListarProdutosQuery : IQuery<IReadOnlyList<ProdutoCatalogo>>`.
  - Rotas:
    - `POST api/v1/produtos` → 201, `Location: /api/v1/produtos/{codigo}`, corpo `{codigo}`;
    - `GET api/v1/produtos`;
    - `PATCH api/v1/produtos/{codigo}` `{nome}` → 204.
  - `IProdutoRepositorio`:
    - `Task<ProdutoTarsys?> ObterParaEditarAsync(string codigo, ct)`;
    - `Task<bool> CodigoOuPrefixoExisteAsync(string codigo, string prefixo, ct)`;
    - `void Adicionar(ProdutoTarsys produto)`.

- [ ] **Step 1: Testes que falham**
  - `Criar_DevolveLocation_ListaTrazOProduto_Auditado`: código novo por teste, como `CenarioPlanos.CodigoNovo`. Exige uma linha em `comum."Auditoria"` com `Entidade = 'Gestao.ProdutoTarsys'`.
  - `Criar_CodigoRepetido_409` e `Criar_PrefixoRepetido_409`: prefixo `"CRM."` com código novo.
  - `Criar_DuasVezesEmParalelo_Um201EUm409`: `Task.WhenAll` de dois POSTs iguais. O índice único vira 409 pelo mesmo mapeamento de violação de unicidade usado em `CriarPlanoHandler`.
  - `Criar_FormatoInvalido_422ComCampo`.
  - `Renomear_204_ListaTrazNomeNovo`.
  - `Renomear_Inexistente_404`.
  - `SemStaff_401`.
- [ ] **Step 2: Rodar e ver falhar** com `dotnet test tests/Tarsys.Backoffice.IntegrationTests --filter ProdutosApiTests`.
- [ ] **Step 3: Implementar**, seguindo `CriarPlanoHandler`: checagem de existência no handler para a mensagem do caso comum, e o índice cobre a corrida.
- [ ] **Step 4: Rodar** o filtro. Expected: PASS.
- [ ] **Step 5: Commit** `feat(produtos): API do staff para cadastrar produtos`

---

### Task 4: API de módulos (criar e editar)

**Files:**
- Modify: `src/Tarsys.Backoffice.Application/Gestao/Features/Produtos/Produtos.cs`
- Modify: `src/Tarsys.Backoffice.Api/Controllers/Gestao/StaffProdutosController.cs`
- Modify: `IProdutoRepositorio` e `ProdutoRepositorio`
- Modify: `docs/contratos/produtos-api.openapi.yaml`
- Test: `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ModulosApiTests.cs`

**Interfaces:**
- Consumes: `Modulo.Criar`/`Editar` (Task 1) e `CriarProdutoCommand` (Task 3, para montar o cenário).
- Produces:
  - `CriarModuloCommand(string Produto, string Codigo, string Nome, int Ordem) : ICommand<string>`.
  - `EditarModuloCommand(string Produto, string Codigo, string Nome, int Ordem) : ICommand<Unit>`.
  - Rotas: `POST api/v1/produtos/{produto}/modulos` → 201 e `PATCH api/v1/produtos/{produto}/modulos/{codigo}` → 204. O `GET` existente em `StaffPlanosController` não muda.
  - No repositório: `Task<Modulo?> ObterModuloParaEditarAsync(string codigo, ct)`, `Task<bool> ModuloExisteAsync(string codigo, ct)` e `void AdicionarModulo(Modulo modulo)`.

- [ ] **Step 1: Testes que falham**
  - `Criar_NoProdutoNovo_AparecenoGetModulos`: cria o produto `AGRO_<n>` e o módulo `<prefixo>CORE`. O `GET api/v1/produtos/{p}/modulos` traz o módulo.
  - `Criar_PrefixoDeOutroProduto_422`: `CRM.X` no produto novo.
  - `Criar_NoBackoffice_422`.
  - `Criar_ProdutoInexistente_404`.
  - `Criar_CodigoRepetido_409`.
  - `Editar_MudaNomeEOrdem_204`.
  - `Criar_NaoEntraEmPlanoNemGeraEvento`: o número de linhas em `comum."OutboxMensagem"` não muda.
- [ ] **Step 2: Rodar e ver falhar** com `--filter ModulosApiTests`.
- [ ] **Step 3: Implementar.** Produto inexistente → `NaoEncontrado`. O resto segue a validação do domínio.
- [ ] **Step 4: Rodar.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(produtos): API do staff para cadastrar módulos`

---

### Task 5: Gestão lê o catálogo (planos, cobrança, licenças, configuração, parâmetros, avisos)

**Files:**
- Modify: `src/Tarsys.Backoffice.Domain/Gestao/Planos/Plano.cs`. Remover `PrefixoModulo(string)`. `Validar` usa `produto.PrefixoModulo` para o `CORE`. `Criar`/`Editar` já recebem `ProdutoTarsys`; se `Editar` só tiver o código, o handler passa o `ProdutoTarsys`.
- Modify: `src/Tarsys.Backoffice.Domain/Gestao/Parametros/ParametroDefinicao.cs:100-110`. `CriarDeProduto(..., string modulo, string? prefixoProduto, ...)`. Prefixo nulo → o mesmo erro de hoje, com a mensagem "Só os módulos dos produtos recebem definição pela API.". A chave começa com `prefixoProduto.ToLowerInvariant()`. A checagem de `Editar` (linha ~149, "é do Backoffice") continua igual.
- Modify: `src/Tarsys.Backoffice.Application/Gestao/Features/Planos/Planos.cs` (sai `RegrasPlano.Produtos`, `ProdutoValido` e `MensagemProduto`).
- Modify: `src/Tarsys.Backoffice.Application/Gestao/Features/Cobranca/Precos.cs:38-40` e `Faturas.cs:145-146`.
- Modify: `src/Tarsys.Backoffice.Application/Gestao/Features/Licencas/Licencas.cs:115` e `ReprovisionarProduto.cs:21`.
- Modify: `src/Tarsys.Backoffice.Application/Gestao/Features/Configuracao/ObterConfiguracao.cs:58` e `src/Tarsys.Backoffice.Api/Controllers/Integracao/ConfiguracaoController.cs:26`.
- Modify: `src/Tarsys.Backoffice.Application/Gestao/Features/Parametros/Parametros.cs`. Saem `RegrasParametro.Produtos` e `PrefixoModulo`. As linhas 131/138 usam `ExisteAsync`, e as linhas 309/331 usam `ObterAsync(...).PrefixoModulo`. O handler de criação de definição passa `(await catalogo.DoModuloAsync(modulo))?.PrefixoModulo`.
- Modify: `src/Tarsys.Backoffice.Application/Gestao/Produtos/AvisosProdutos.cs:76-84`. `ProdutoDoModulo` vira `async`, via `catalogo.DoModuloAsync`, e os dois chamadores se ajustam.
- Modify: `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/ConsultaConfiguracao.cs:62`, `EfetivoDaEmpresa.cs:22` e `ExcecoesModulo.cs:50`. O prefixo vem de `contexto.Set<ProdutoTarsys>()`.
- Remove: `EventosProdutos.ProdutosDeCliente` (`src/Tarsys.Backoffice.Application/Contratos/EventosProdutos.cs:19`). Os usos de Gestão passam para `DeClienteAsync`, e o uso de Identidade fica para a Task 6.
- Test: ajustar `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/PlanoTests.cs` e `ParametroDefinicaoEdicaoTests.cs` à nova assinatura. Criar `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ProdutoNovoGestaoTests.cs`.

**Interfaces:**
- Consumes: `ICatalogoProdutos`, `DeClienteAsync`, `ExisteAsync` e `DoModuloAsync` (Task 2). Para o cenário, `CriarProdutoCommand` e `CriarModuloCommand` pela API (Tasks 3 e 4).

- [ ] **Step 1: Testes que falham** em `ProdutoNovoGestaoTests`, com um produto novo criado pela API e o módulo `<prefixo>CORE`:
  - `Plano_NoProdutoNovo_201`;
  - `Preco_NoProdutoNovo_Aceito`;
  - `Licenca_NoProdutoNovo_201`;
  - `DefinicaoParametro_NoModuloNovo_ChaveComPrefixoMinusculo`: chave `agro_<n>.x`, ou seja, o prefixo em minúsculas mais o nome;
  - `ListarPlanos_ProdutoDesconhecido_422ProdutoDesconhecido`;
  - `DefinicaoParametro_ModuloBackofficeAuth_Recusada` (Review Focus 2);
  - `ValorParametroAuth_NaEmpresa_NaoAvisaProduto` (Review Focus 2): conta as mensagens da outbox antes e depois.
- [ ] **Step 2: Rodar e ver falhar** com `--filter ProdutoNovoGestaoTests`.
- [ ] **Step 3: Implementar** a lista de arquivos acima. Os validators usam `MustAsync`: o `ValidacaoComportamento` já chama `ValidateAsync`.
- [ ] **Step 4: Rodar o filtro e a regressão**
  - `dotnet test tests/Tarsys.Backoffice.UnitTests`
  - `dotnet test tests/Tarsys.Backoffice.IntegrationTests --filter "FullyQualifiedName~Planos|FullyQualifiedName~Cobranca|FullyQualifiedName~Produtos|FullyQualifiedName~Parametros"`
  - Expected: PASS. Ajustar só asserções de texto (`"Produto deve ser CRM ou TARSYSBOT."` → `"Produto desconhecido."`).
  - Conferir: `grep -rn "\"CRM\.\"\|\"BOT\.\"\|RegrasPlano.Produtos\|RegrasCobranca.Produtos\|RegrasParametro.Produtos\|ProdutosDeCliente" src --include=*.cs | grep -v Migrations` → nada.
- [ ] **Step 5: Commit** `refactor(produtos): gestão consulta o catálogo de produtos`

---

### Task 6: Identidade lê o catálogo (acessos, suporte, revogação)

**Files:**
- Modify: `src/Tarsys.Backoffice.Domain/Identidade/Acessos/Acesso.cs:13,140-143`.
  - Sai `_produtosDoCliente`.
  - `Criar(...)` e o método de alteração (o que contém a linha 140) recebem `IReadOnlyCollection<string> produtosDeCliente`.
  - Mensagem: `"Clientes recebem só produtos do catálogo."`.
- Modify: `src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/Acessos.cs:152` e os chamadores da alteração. A lista vem de `(await catalogo.ListarAsync()).Where(Licenciavel).Select(Codigo)`.
- Modify: `src/Tarsys.Backoffice.Domain/Identidade/Suporte/SessaoSuporte.cs:31` (sai `Produtos`). Ajustar `ConsultasSuporte.cs:34` e `SessoesSuporte.cs:75` para `DeClienteAsync`.
- Modify: `src/Tarsys.Backoffice.Infrastructure/Seguranca/EnderecosSuporte.cs:40-43`. Sai o ramo do produto (ver o desvio nas Global Constraints).
- Modify: `src/Tarsys.Backoffice.Application/Identidade/Portas.cs:136-137`. `Destinos` filtra `p != ProdutoTarsys.Backoffice`. Todo produto do acesso já passou pelo catálogo.
- Test: ajustar os testes unitários de `Acesso`, em `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/`, e `tests/Tarsys.Backoffice.UnitTests/Infrastructure/EnderecosSuporteTests.cs`. O caso "produto fora de CRM/TARSYSBOT" sai. Criar `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ProdutoNovoIdentidadeTests.cs`.

**Interfaces:**
- Consumes: `ICatalogoProdutos` (Task 2). As APIs de produto e módulo (Tasks 3 e 4) montam o cenário.

- [ ] **Step 1: Testes que falham**
  - `AcessoCliente_ComProdutoNovo_Criado`: o administrador da empresa recebe o produto novo.
  - `AcessoCliente_ProdutoInexistente_Recusado`.
  - `AbrirSuporte_NoProdutoNovo_201`: com licença do produto novo. `urlEntrada` vem nulo, porque não há rota configurada.
  - `AbrirSuporte_ProdutoBackoffice_422`.
- [ ] **Step 2: Rodar e ver falhar** com `--filter ProdutoNovoIdentidadeTests`.
- [ ] **Step 3: Implementar** a lista acima.
- [ ] **Step 4: Rodar**
  - Os testes unitários.
  - `dotnet test tests/Tarsys.Backoffice.IntegrationTests --filter "FullyQualifiedName~Identidade|FullyQualifiedName~Suporte|FullyQualifiedName~Produtos"`
  - Conferir: `grep -rn "SessaoSuporte.Produtos\|_produtosDoCliente" src --include=*.cs` → nada.
  - Expected: PASS.
- [ ] **Step 5: Commit** `refactor(produtos): identidade consulta o catálogo de produtos`

---

### Task 7: Clientes OIDC com `Produto` na configuração

**Files:**
- Modify: `src/Tarsys.Backoffice.Api/Seguranca/Oidc/ClientesOidcConfigurados.cs`.
  - `ClienteOidcOpcoes.Produto : string?`.
  - Em `CadastrarAsync`, depois de cadastrar:
    - cliente com `Produto` inexistente no catálogo → `LogWarning`;
    - cliente sem `Produto` e fora de `backoffice-web`/`conta-web` → `LogError("Cliente OIDC {Cliente} sem Produto: o login dele será recusado.")`.
- Create: `src/Tarsys.Backoffice.Application/Identidade/Features/Oidc/IClientesProduto.cs`. Implementação `ClientesProdutoConfigurados` em `src/Tarsys.Backoffice.Api/Seguranca/Oidc/`, singleton, lida de `IOptions`/`IConfiguration` na seção `Oidc:Clientes`.
- Modify: `src/Tarsys.Backoffice.Application/Identidade/Features/Oidc/EmitirToken.cs`.
  - `ClientesOidc`: saem `Crm` e `Bot`.
  - `Regra(...)` vira um método de instância no handler que usa `IClientesProduto`:
    - `backoffice-web`/`conta-web` com as regras de hoje;
    - cliente público com `Produto` → `(Produto, Produto, c => c != Cargo.StaffTarsys)`;
    - outro → nulo.
  - Suporte (linha 181): aceita cliente público com `Produto`.
  - Antes de emitir, a regra do produto confere `DeClienteAsync(produto)`. Um produto apagado da configuração ou não licenciável é recusado com `Negado`.
- Modify: `src/Tarsys.Backoffice.Application/Identidade/Features/Oidc/EmitirTokenServico.cs`. `ClientesServico.CrmApi`/`BotApi`/`EhServico` são substituídos por `IClientesProduto.ProdutoDoServico(clienteId)`.
- Modify: `src/Tarsys.Backoffice.Api/Seguranca/ServicoConfiguracao.cs:22-29`. O mapa sai, e `ProdutoDoCliente` usa `IClientesProduto.ProdutoDoServico`. Como é estático, passa a ser resolvido no handler de autorização por `IServiceProvider`/DI.
- Modify: `tests/Tarsys.Backoffice.IntegrationTests/Infra/BackofficeFactory.cs:104-128`. Acrescentar `Produto`: `crm-web`/`crm-api` = `CRM`, `bot-web`/`bot-api` = `TARSYSBOT`. Acrescentar `agro-web` (público, `https://agro.teste/callback`) e `agro-api` (confidencial, segredo de teste) com `Produto = AGRO`. O produto `AGRO` não existe no seed; ele é criado pelos testes da Task 8.
- Modify: `docs/processo/homologacao-render.md`. Variáveis `Oidc__Clientes__crm-web__Produto=CRM` e equivalentes para os 4 clientes, marcadas como **obrigatórias antes do deploy** (Review Focus 1).
- Test: `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/ClientesProdutoTests.cs` e `tests/Tarsys.Backoffice.IntegrationTests/Oidc/ClienteSemProdutoTests.cs`.

**Interfaces:**
- Produces:

```csharp
namespace Tarsys.Backoffice.Application.Identidade.Features.Oidc;
public interface IClientesProduto
{
    /// <summary>Produto do front público (authorize/refresh); nulo se o cliente não declara produto.</summary>
    string? ProdutoDoFront(string clienteId);
    /// <summary>Produto do cliente de serviço (confidencial, client credentials); nulo se não é serviço.</summary>
    string? ProdutoDoServico(string clienteId);
}
```

- [ ] **Step 1: Testes que falham**
  - Unitários, com as opções em memória:
    - `ProdutoDoFront_PublicoComProduto`;
    - `ProdutoDoFront_Confidencial_Nulo`;
    - `ProdutoDoServico_ConfidencialComProduto`;
    - `SemProduto_Nulo`.
  - Integração:
    - `ClienteSemProduto_LogaErroNaSubida`: uma factory derivada sem `crm-web:Produto`, com `CapturaDeLogs`;
    - `ClienteSemProduto_AuthorizeRecusado`.
- [ ] **Step 2: Rodar e ver falhar.**
- [ ] **Step 3: Implementar** a lista acima.
- [ ] **Step 4: Rodar a regressão inteira do OIDC e do suporte**
  - `dotnet test tests/Tarsys.Backoffice.IntegrationTests --filter "FullyQualifiedName~Oidc|FullyQualifiedName~Suporte|FullyQualifiedName~Produtos"`
  - Conferir: `grep -rn "ClientesOidc.Crm\|ClientesOidc.Bot\|ClientesServico.CrmApi\|ClientesServico.BotApi" src` → nada.
  - Expected: PASS.
- [ ] **Step 5: Commit** `refactor(produtos): cliente OIDC declara o produto na configuração`

---

### Task 8: "Pronto quando" de ponta a ponta e documentação

**Files:**
- Create: `tests/Tarsys.Backoffice.IntegrationTests/Produtos/ProntoQuandoCatalogoTests.cs`
- Modify: `docs/contratos/token.md`: `aud` = código do produto do catálogo, em vez de `CRM`/`TARSYSBOT`/`BACKOFFICE` fixos.
- Modify: `docs/produto/visao-e-arquitetura.md` §8.1: o produto passa a ser cadastro do staff, com o passo a passo de lançar um produto:
  - `POST api/v1/produtos`;
  - `POST .../modulos` (pelo menos `<PREFIXO>CORE`);
  - plano e preço;
  - no `appsettings`, `Oidc:Clientes:<produto>-web`/`-api` com `Produto`, `Outbox:Destinos:<PRODUTO>` e `Suporte:UrlEntrada:<PRODUTO>`.
- Modify: `docs/produto/roadmap-features.md`. A linha nova `010 catalogo-produtos` entra com `Feita`. `sessao-por-produto` vira `011`, com dependência `010`. Ajustar o link na §7.5 da visão. **Atenção:** estes dois arquivos têm alterações do Lucas ainda não commitadas. Edite em cima delas e não as descarte.

**Interfaces:**
- Consumes: tudo das Tasks 3 a 7. Na configuração de teste, os clientes `agro-web`/`agro-api` (Task 7).

- [ ] **Step 1: Teste que falha** `ProdutoAgro_SemMudarCodigo_FuncionaDePontaAPonta`. Usa o código literal `AGRO` (único teste que cria esse código; os outros usam códigos aleatórios), com prefixo `AGRO.`:
  1. O staff cria o produto e o módulo `AGRO.CORE`, um plano com `["AGRO.CORE"]` e um preço.
  2. Cria uma empresa e uma licença do `AGRO`, e um acesso com `Produtos = ["AGRO"]`.
  3. O login em `agro-web` (como `LoginColaboradorTests`) devolve um token com `aud == "AGRO"`, e o refresh funciona.
  4. O staff abre sessão de suporte no `AGRO` → 201.
  5. O `agro-api` faz client credentials, e `GET /configuracao?produto=AGRO` dá 200 com o módulo `AGRO.CORE`.
  6. Nenhuma linha de código de produção cita `AGRO`: `grep -rn "AGRO" src --include=*.cs` não retorna nada (conferência manual registrada no commit).
- [ ] **Step 2: Rodar** com `--filter ProntoQuandoCatalogoTests`. Expected: PASS. Se falhar, a falha aponta uma lista fixa que sobrou: corrigir na task dona.
- [ ] **Step 3: Suíte completa**
  - `dotnet build -warnaserror`
  - `dotnet test`
  - Expected: tudo verde, sem warnings.
- [ ] **Step 4: Atualizar os documentos** da lista acima.
- [ ] **Step 5: Commit** `test(produtos): pronto quando do catálogo dinâmico e documentação`

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>T012 (spec 007, US1, FR-001–FR-006, FR-027): catálogo de planos pela API do staff.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class PlanosTests(BackofficeFactory factory)
{
    private static readonly string[] _soCoreBot = ["BOT.CORE"];
    private static readonly string[] _soCoreCrm = ["CRM.CORE"];
    private static readonly string[] _coreECampanhas = ["BOT.CORE", "BOT.CAMPANHAS"];
    private readonly CenarioPlanos _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Staff => _cenario.Staff;

    [Fact]
    public async Task Criar_DevolveLocation_DetalheTrazModulosLimitesEVersao_Auditado()
    {
        var codigo = CenarioPlanos.CodigoNovo("BOT");

        var resposta = await _cenario.PostarPlanoAsync("TARSYSBOT", codigo, ["BOT.CORE", "BOT.AUTOMACOES"],
            new Dictionary<string, int> { ["MaxUsuarios"] = 2, ["MaxInstancias"] = 1 }, "Bot inicial", "Para começar");

        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var criado = await CenarioPlanos.JsonAsync(resposta);
        var id = criado.RootElement.GetProperty("id").GetGuid();
        resposta.Headers.Location!.ToString().Should().Be($"/api/v1/planos/{id}");

        using var detalhe = await _cenario.DetalhePlanoAsync(id);
        var plano = detalhe.RootElement;
        plano.GetProperty("produto").GetString().Should().Be("TARSYSBOT");
        plano.GetProperty("codigo").GetString().Should().Be(codigo);
        plano.GetProperty("nome").GetString().Should().Be("Bot inicial");
        plano.GetProperty("descricao").GetString().Should().Be("Para começar");
        plano.GetProperty("situacao").GetString().Should().Be("Ativo");
        plano.GetProperty("licencas").GetInt32().Should().Be(0);
        plano.GetProperty("modulos").EnumerateArray().Select(m => m.GetString()).Should().Equal("BOT.AUTOMACOES", "BOT.CORE");
        plano.GetProperty("limites").GetProperty("MaxUsuarios").GetInt32().Should().Be(2);
        plano.GetProperty("limites").GetProperty("MaxInstancias").GetInt32().Should().Be(1);
        plano.GetProperty("limites").TryGetProperty("MaxUnidades", out _).Should().BeFalse("chave ausente = sem limite");
        plano.GetProperty("parametros").GetArrayLength().Should().Be(0);
        plano.GetProperty("versao").GetString().Should()
            .Be(await factory.ConsultarAsync<string>($"select xmin::text from gestao.\"Plano\" where \"Id\" = '{id}'"));
        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Plano' and \"EntidadeId\" = '{id}'"))
            .Should().Be(1);
    }

    [Fact]
    public async Task Criar_CodigoRepetidoNoProduto409_MesmoCodigoEmOutroProdutoPassa()
    {
        var codigo = CenarioPlanos.CodigoNovo("DUP");
        (await _cenario.PostarPlanoAsync("CRM", codigo, ["CRM.CORE"])).StatusCode.Should().Be(HttpStatusCode.Created);

        var repetido = await _cenario.PostarPlanoAsync("CRM", codigo, ["CRM.CORE"]);
        var outroProduto = await _cenario.PostarPlanoAsync("TARSYSBOT", codigo, ["BOT.CORE"]);

        repetido.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CenarioPlanos.CodigoErroAsync(repetido)).Should().Be("CONFLITO");
        outroProduto.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    public static TheoryData<string, string[], object?, string> Invalidos => new()
    {
        { "CRM", ["CRM.CORE", "BOT.CAMPANHAS"], null, "modulos" },
        { "CRM", ["CRM.FUNIL"], null, "modulos" },
        { "CRM", ["CRM.CORE"], new Dictionary<string, int> { ["MaxPedidos"] = 3 }, "limites.MaxPedidos" },
        { "CRM", ["CRM.CORE"], new Dictionary<string, int> { ["MaxUsuarios"] = -1 }, "limites.MaxUsuarios" },
    };

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task Criar_ModuloOuLimiteInvalido_400NoCampo(string produto, string[] modulos, object? limites, string campo)
    {
        var resposta = await _cenario.PostarPlanoAsync(produto, CenarioPlanos.CodigoNovo(), modulos, limites);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await CenarioPlanos.JsonAsync(resposta);
        json.RootElement.GetProperty("errors").TryGetProperty(campo, out _).Should().BeTrue(json.RootElement.ToString());
    }

    [Fact]
    public async Task Criar_CodigoForaDoPadraoOuProdutoNaoVendido_Recusa()
    {
        (await _cenario.PostarPlanoAsync("CRM", "minusculo", ["CRM.CORE"])).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _cenario.PostarPlanoAsync("BACKOFFICE", CenarioPlanos.CodigoNovo(), ["BACKOFFICE.AUTH"])).StatusCode
            .Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Listar_PorProdutoESituacao_ComContagemDeLicencas()
    {
        var plano = await _cenario.PlanoAsync("CRM", ["CRM.CORE", "CRM.FUNIL"]);
        var arquivado = await _cenario.PlanoAsync("CRM", ["CRM.CORE"]);
        await _cenario.EmpresaAsync(plano);
        await _cenario.EmpresaAsync(plano);
        (await Staff.PostAsync($"/api/v1/planos/{arquivado.Id}/arquivar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var ativos = JsonDocument.Parse(await Staff.GetStringAsync("/api/v1/planos?produto=CRM&situacao=Ativo", Ct));
        using var arquivados = JsonDocument.Parse(await Staff.GetStringAsync("/api/v1/planos?produto=CRM&situacao=Arquivado", Ct));
        using var bot = JsonDocument.Parse(await Staff.GetStringAsync("/api/v1/planos?produto=TARSYSBOT", Ct));

        var item = ativos.RootElement.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == plano.Id);
        item.GetProperty("licencas").GetInt32().Should().Be(2);
        item.GetProperty("codigo").GetString().Should().Be(plano.Codigo);
        ativos.RootElement.EnumerateArray().Should().NotContain(p => p.GetProperty("id").GetGuid() == arquivado.Id);
        arquivados.RootElement.EnumerateArray().Should().Contain(p => p.GetProperty("id").GetGuid() == arquivado.Id);
        bot.RootElement.EnumerateArray().Should().OnlyContain(p => p.GetProperty("produto").GetString() == "TARSYSBOT");
        (await Staff.GetAsync("/api/v1/planos?situacao=Rascunho", Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Editar_ComVersaoAtual_EVersaoVelha409()
    {
        var plano = await _cenario.PlanoAsync("TARSYSBOT", ["BOT.CORE"]);
        var versao = await _cenario.VersaoPlanoAsync(plano.Id);

        var editado = await Staff.PutAsJsonAsync($"/api/v1/planos/{plano.Id}", new
        {
            nome = "Bot completo",
            descricao = (string?)null,
            modulos = _coreECampanhas,
            limites = new Dictionary<string, int> { ["MaxMensagensMes"] = 1000 },
            versao,
        }, Ct);
        var velho = await Staff.PutAsJsonAsync($"/api/v1/planos/{plano.Id}",
            new { nome = "Outro", modulos = _soCoreBot, limites = new { }, versao }, Ct);

        editado.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var detalhe = await _cenario.DetalhePlanoAsync(plano.Id);
        detalhe.RootElement.GetProperty("nome").GetString().Should().Be("Bot completo");
        detalhe.RootElement.GetProperty("codigo").GetString().Should().Be(plano.Codigo);
        detalhe.RootElement.GetProperty("modulos").EnumerateArray().Select(m => m.GetString()).Should().Equal("BOT.CAMPANHAS", "BOT.CORE");
        detalhe.RootElement.GetProperty("limites").GetProperty("MaxMensagensMes").GetInt32().Should().Be(1000);
        velho.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CenarioPlanos.CodigoErroAsync(velho)).Should().Be("CONFLITO");
        (await Staff.PutAsJsonAsync($"/api/v1/planos/{Guid.NewGuid()}",
            new { nome = "X", modulos = _soCoreBot, limites = new { }, versao = "1" }, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ArquivarEReativar_NaMesmaSituacao409()
    {
        var plano = await _cenario.PlanoAsync("CRM", ["CRM.CORE"]);

        (await Staff.PostAsync($"/api/v1/planos/{plano.Id}/arquivar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var deNovo = await Staff.PostAsync($"/api/v1/planos/{plano.Id}/arquivar", null, Ct);
        (await Staff.PostAsync($"/api/v1/planos/{plano.Id}/reativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        deNovo.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Staff.PostAsync($"/api/v1/planos/{plano.Id}/apagar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound, "a rota só aceita arquivar e reativar, como no contrato");
        (await Staff.PostAsync($"/api/v1/planos/{Guid.NewGuid()}/arquivar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Plano' and \"EntidadeId\" = '{plano.Id}'"))
            .Should().Be(3, "criar, arquivar e reativar");
    }

    [Fact]
    public async Task ModulosDoProduto_NaOrdemDoCatalogo_ProdutoInvalido400()
    {
        using var bot = JsonDocument.Parse(await Staff.GetStringAsync("/api/v1/produtos/TARSYSBOT/modulos", Ct));

        bot.RootElement.EnumerateArray().Select(m => m.GetProperty("codigo").GetString())
            .Should().Equal("BOT.CORE", "BOT.ATENDIMENTO", "BOT.AUTOMACOES", "BOT.CAMPANHAS", "BOT.FLUXOS");
        bot.RootElement[0].GetProperty("nome").GetString().Should().Be("Núcleo");
        bot.RootElement[0].GetProperty("ordem").GetInt32().Should().Be(1);
        (await Staff.GetAsync("/api/v1/produtos/BACKOFFICE/modulos", Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task TokenQueNaoEDoStaff_403()
    {
        var empresa = await _cenario.Identidades.EmpresaAsync("CRM");
        var admin = await _cenario.Identidades.AcessoAsync(empresa, Domain.Identidade.Acessos.Cargo.Administrador, unidades: []);
        var http = await _cenario.MinhaEmpresa.ClienteAsync(admin);

        (await http.GetAsync("/api/v1/planos", Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await http.PostAsJsonAsync("/api/v1/planos", new { produto = "CRM", codigo = "X_Y", nome = "X", modulos = _soCoreCrm }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}

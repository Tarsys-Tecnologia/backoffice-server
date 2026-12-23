using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Planos;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>API do staff para cadastrar produtos (<c>api/v1/produtos</c>): criar, listar e renomear.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProdutosApiTests(BackofficeFactory factory)
{
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Sufixo único por teste (o banco é compartilhado pela coleção).</summary>
    private static string Sufixo() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private Task<HttpResponseMessage> PostarAsync(string codigo, string prefixo, string nome = "Produto de teste") =>
        _staff.PostAsJsonAsync("/api/v1/produtos", new { codigo, nome, prefixoModulo = prefixo }, Ct);

    private async Task<JsonElement[]> ListarAsync()
    {
        var resposta = await _staff.GetAsync("/api/v1/produtos", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return [.. (await CenarioPlanos.JsonAsync(resposta)).RootElement.EnumerateArray().Select(e => e.Clone())];
    }

    [Fact]
    public async Task Criar_DevolveLocation_ListaTrazOProduto_Auditado()
    {
        var codigo = $"P{Sufixo()}";

        var resposta = await PostarAsync(codigo, $"{codigo}.", "Produto novo");

        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        resposta.Headers.Location!.ToString().Should().Be($"/api/v1/produtos/{codigo}");
        using var corpo = await CenarioPlanos.JsonAsync(resposta);
        corpo.RootElement.GetProperty("codigo").GetString().Should().Be(codigo);
        var produto = (await ListarAsync()).Single(p => p.GetProperty("codigo").GetString() == codigo);
        produto.GetProperty("nome").GetString().Should().Be("Produto novo");
        produto.GetProperty("licenciavel").GetBoolean().Should().BeTrue();
        produto.GetProperty("prefixoModulo").GetString().Should().Be($"{codigo}.");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.ProdutoTarsys' and \"EntidadeId\" = '{codigo}'"))
            .Should().Be(1);
    }

    [Fact]
    public async Task Criar_CodigoRepetido_409()
    {
        var codigo = $"P{Sufixo()}";
        (await PostarAsync(codigo, $"{codigo}.")).StatusCode.Should().Be(HttpStatusCode.Created);

        var repetido = await PostarAsync(codigo, $"X{Sufixo()}.");

        repetido.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CenarioPlanos.CodigoErroAsync(repetido)).Should().Be("CONFLITO");
    }

    [Fact]
    public async Task Criar_PrefixoRepetido_409()
    {
        var existente = $"P{Sufixo()}";
        (await PostarAsync(existente, $"{existente}.")).StatusCode.Should().Be(HttpStatusCode.Created);

        var resposta = await PostarAsync($"P{Sufixo()}", $"{existente}.");

        resposta.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CenarioPlanos.CodigoErroAsync(resposta)).Should().Be("CONFLITO");
    }

    [Fact]
    public async Task Criar_DuasVezesEmParalelo_Um201EUm409()
    {
        var codigo = $"P{Sufixo()}";

        var respostas = await Task.WhenAll(PostarAsync(codigo, $"{codigo}."), PostarAsync(codigo, $"{codigo}."));

        respostas.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.Created, HttpStatusCode.Conflict]);
    }

    [Fact]
    public async Task Criar_FormatoInvalido_400ComCampo()
    {
        var resposta = await PostarAsync("minusculo", "sem-ponto", new string('x', 101));

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await CenarioPlanos.JsonAsync(resposta);
        var campos = json.RootElement.GetProperty("errors");
        campos.TryGetProperty("codigo", out _).Should().BeTrue();
        campos.TryGetProperty("prefixoModulo", out _).Should().BeTrue();
        campos.TryGetProperty("nome", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Renomear_204_ListaTrazNomeNovo()
    {
        var codigo = $"P{Sufixo()}";
        (await PostarAsync(codigo, $"{codigo}.", "Antigo")).StatusCode.Should().Be(HttpStatusCode.Created);

        var resposta = await _staff.PatchAsJsonAsync($"/api/v1/produtos/{codigo}", new { nome = "Novo nome" }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ListarAsync()).Single(p => p.GetProperty("codigo").GetString() == codigo).GetProperty("nome").GetString().Should().Be("Novo nome");
    }

    [Fact]
    public async Task Renomear_Inexistente_404()
    {
        var resposta = await _staff.PatchAsJsonAsync($"/api/v1/produtos/N{Sufixo()}", new { nome = "Qualquer" }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CenarioPlanos.CodigoErroAsync(resposta)).Should().Be("NAO_ENCONTRADO");
    }

    private async Task<string> CriarProdutoAsync()
    {
        var codigo = $"P{Sufixo()}";
        (await PostarAsync(codigo, $"{codigo}.")).StatusCode.Should().Be(HttpStatusCode.Created);
        return codigo;
    }

    private async Task<JsonElement> SessaoAsync(string codigo) =>
        (await ListarAsync()).Single(p => p.GetProperty("codigo").GetString() == codigo).GetProperty("sessao");

    [Fact]
    public async Task DefinirSessao_Valida_204EGetDevolveOPerfil()
    {
        var codigo = await CriarProdutoAsync();

        var resposta = await _staff.PutAsJsonAsync($"/api/v1/produtos/{codigo}/sessao",
            new { colaboradorOciosoMinutos = 10080, colaboradorMaximoHoras = 720 }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var sessao = await SessaoAsync(codigo);
        sessao.GetProperty("colaboradorOciosoMinutos").GetInt32().Should().Be(10080);
        sessao.GetProperty("colaboradorMaximoHoras").GetInt32().Should().Be(720);
        sessao.GetProperty("tokenAcessoMinutos").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task DefinirSessao_TudoNulo_VoltaAHerdar()
    {
        var codigo = await CriarProdutoAsync();
        (await _staff.PutAsJsonAsync($"/api/v1/produtos/{codigo}/sessao",
            new { tokenAcessoMinutos = 10, privilegiadaMaximoHoras = 8 }, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var resposta = await _staff.PutAsJsonAsync($"/api/v1/produtos/{codigo}/sessao", new { }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var sessao = await SessaoAsync(codigo);
        sessao.EnumerateObject().Should().HaveCount(5).And.OnlyContain(c => c.Value.ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task DefinirSessao_OciosoAcimaDoMaximoHerdado_400EPerfilAnteriorIntacto()
    {
        var codigo = await CriarProdutoAsync();
        (await _staff.PutAsJsonAsync($"/api/v1/produtos/{codigo}/sessao",
            new { tokenAcessoMinutos = 10 }, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var resposta = await _staff.PutAsJsonAsync($"/api/v1/produtos/{codigo}/sessao", new { colaboradorOciosoMinutos = 10080 }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await CenarioPlanos.JsonAsync(resposta);
        json.RootElement.GetProperty("errors").TryGetProperty("colaboradorOciosoMinutos", out _).Should().BeTrue();
        var sessao = await SessaoAsync(codigo);
        sessao.GetProperty("tokenAcessoMinutos").GetInt32().Should().Be(10);
        sessao.GetProperty("colaboradorOciosoMinutos").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task DefinirSessao_ForaDoTeto_400()
    {
        var codigo = await CriarProdutoAsync();

        var resposta = await _staff.PutAsJsonAsync($"/api/v1/produtos/{codigo}/sessao", new { colaboradorMaximoHoras = 721 }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await CenarioPlanos.JsonAsync(resposta);
        json.RootElement.GetProperty("errors").TryGetProperty("colaboradorMaximoHoras", out _).Should().BeTrue();
    }

    [Fact]
    public async Task DefinirSessao_Backoffice_422()
    {
        var resposta = await _staff.PutAsJsonAsync("/api/v1/produtos/BACKOFFICE/sessao", new { tokenAcessoMinutos = 10 }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task DefinirSessao_BackofficeComOciosoAcimaDoMaximo_422()
    {
        var resposta = await _staff.PutAsJsonAsync("/api/v1/produtos/BACKOFFICE/sessao", new { colaboradorOciosoMinutos = 10080 }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task DefinirSessao_FaixaInvalidaJuntoComOciosoAcimaDoMaximo_AcusaAFaixa()
    {
        var codigo = await CriarProdutoAsync();

        var resposta = await _staff.PutAsJsonAsync($"/api/v1/produtos/{codigo}/sessao",
            new { colaboradorMaximoHoras = 0, colaboradorOciosoMinutos = 10 }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await CenarioPlanos.JsonAsync(resposta);
        json.RootElement.GetProperty("errors").TryGetProperty("colaboradorMaximoHoras", out _).Should().BeTrue();
    }

    [Fact]
    public async Task DefinirSessao_PrivilegiadaOciosoAcimaDoMaximo_400()
    {
        var codigo = await CriarProdutoAsync();

        var resposta = await _staff.PutAsJsonAsync($"/api/v1/produtos/{codigo}/sessao",
            new { privilegiadaOciosoMinutos = 121, privilegiadaMaximoHoras = 2 }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await CenarioPlanos.JsonAsync(resposta);
        json.RootElement.GetProperty("errors").TryGetProperty("privilegiadaOciosoMinutos", out _).Should().BeTrue();
    }

    [Fact]
    public async Task DefinirSessao_OciosoIgualAoMaximo_204()
    {
        var codigo = await CriarProdutoAsync();

        var resposta = await _staff.PutAsJsonAsync($"/api/v1/produtos/{codigo}/sessao",
            new { privilegiadaOciosoMinutos = 120, privilegiadaMaximoHoras = 2 }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task DefinirSessao_ProdutoInexistente_404()
    {
        var resposta = await _staff.PutAsJsonAsync($"/api/v1/produtos/N{Sufixo()}/sessao", new { tokenAcessoMinutos = 10 }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DefinirSessao_SemChaveStaff_401()
    {
        using var anonimo = factory.CreateClient();

        (await anonimo.PutAsJsonAsync("/api/v1/produtos/ABC/sessao", new { tokenAcessoMinutos = 10 }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SemStaff_401()
    {
        using var anonimo = factory.CreateClient();

        (await anonimo.GetAsync("/api/v1/produtos", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonimo.PostAsJsonAsync("/api/v1/produtos", new { codigo = "ABC", nome = "x", prefixoModulo = "ABC." }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

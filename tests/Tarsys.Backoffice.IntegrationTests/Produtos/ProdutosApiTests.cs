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

    [Fact]
    public async Task SemStaff_401()
    {
        using var anonimo = factory.CreateClient();

        (await anonimo.GetAsync("/api/v1/produtos", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonimo.PostAsJsonAsync("/api/v1/produtos", new { codigo = "ABC", nome = "x", prefixoModulo = "ABC." }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

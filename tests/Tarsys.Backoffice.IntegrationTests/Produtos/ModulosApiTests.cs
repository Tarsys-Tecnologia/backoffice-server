using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Planos;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>API do staff para cadastrar módulos (<c>api/v1/produtos/{produto}/modulos</c>): criar e editar.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ModulosApiTests(BackofficeFactory factory)
{
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Cria um produto novo (código e prefixo únicos) e devolve o código; o prefixo é <c>{código}.</c>.</summary>
    private async Task<string> CriarProdutoAsync()
    {
        var codigo = $"P{Guid.NewGuid():N}"[..9].ToUpperInvariant();
        var resposta = await _staff.PostAsJsonAsync("/api/v1/produtos", new { codigo, nome = "Produto de teste", prefixoModulo = $"{codigo}." }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        return codigo;
    }

    private Task<HttpResponseMessage> PostarAsync(string produto, string codigo, string nome = "Núcleo", int ordem = 1) =>
        _staff.PostAsJsonAsync($"/api/v1/produtos/{produto}/modulos", new { codigo, nome, ordem }, Ct);

    private async Task<(string Nome, int Ordem)> LerAsync(string codigo) =>
        (await factory.ConsultarAsync<string>($"select \"Nome\" from gestao.\"Modulo\" where \"Codigo\" = '{codigo}'"),
            await factory.ConsultarAsync<int>($"select \"Ordem\" from gestao.\"Modulo\" where \"Codigo\" = '{codigo}'"));

    [Fact]
    public async Task Criar_NoProdutoNovo_GravaEAudita()
    {
        var produto = await CriarProdutoAsync();

        var resposta = await PostarAsync(produto, $"{produto}.CORE", "Núcleo", 1);

        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        resposta.Headers.Location!.ToString().Should().Be($"/api/v1/produtos/{produto}/modulos/{produto}.CORE");
        (await LerAsync($"{produto}.CORE")).Should().Be(("Núcleo", 1));
        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Modulo' and \"EntidadeId\" = '{produto}.CORE'"))
            .Should().Be(1);
    }

    [Fact]
    public async Task Criar_NoProdutoNovo_AparecenoGetModulos()
    {
        var produto = await CriarProdutoAsync();
        (await PostarAsync(produto, $"{produto}.CORE", "NÃºcleo", 1)).StatusCode.Should().Be(HttpStatusCode.Created);

        var resposta = await _staff.GetAsync($"/api/v1/produtos/{produto}/modulos", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await CenarioPlanos.JsonAsync(resposta);
        json.RootElement.EnumerateArray().Select(m => m.GetProperty("codigo").GetString()).Should().Equal($"{produto}.CORE");
    }

    [Fact]
    public async Task Criar_PrefixoDeOutroProduto_400ComCampo()
    {
        var produto = await CriarProdutoAsync();

        var resposta = await PostarAsync(produto, "CRM.X");

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await CenarioPlanos.JsonAsync(resposta);
        json.RootElement.GetProperty("errors").TryGetProperty("codigo", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Criar_NoBackoffice_422()
    {
        var resposta = await PostarAsync("BACKOFFICE", "BACKOFFICE.CORE");

        resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CenarioPlanos.CodigoErroAsync(resposta)).Should().Be("REGRA_NEGOCIO");
    }

    [Fact]
    public async Task Criar_ProdutoInexistente_404()
    {
        var resposta = await PostarAsync("NAOEXISTE", "NAOEXISTE.CORE");

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CenarioPlanos.CodigoErroAsync(resposta)).Should().Be("NAO_ENCONTRADO");
    }

    [Fact]
    public async Task Criar_CodigoRepetido_409()
    {
        var produto = await CriarProdutoAsync();
        (await PostarAsync(produto, $"{produto}.CORE", ordem: 1)).StatusCode.Should().Be(HttpStatusCode.Created);

        var repetido = await PostarAsync(produto, $"{produto}.CORE", ordem: 2);

        repetido.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CenarioPlanos.CodigoErroAsync(repetido)).Should().Be("CONFLITO");
    }

    [Fact]
    public async Task Criar_OrdemRepetida_409()
    {
        var produto = await CriarProdutoAsync();
        (await PostarAsync(produto, $"{produto}.CORE", ordem: 1)).StatusCode.Should().Be(HttpStatusCode.Created);

        var repetida = await PostarAsync(produto, $"{produto}.FUNIL", ordem: 1);

        repetida.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CenarioPlanos.CodigoErroAsync(repetida)).Should().Be("CONFLITO");
    }

    [Fact]
    public async Task Editar_MudaNomeEOrdem_204()
    {
        var produto = await CriarProdutoAsync();
        (await PostarAsync(produto, $"{produto}.CORE", "Antigo", 1)).StatusCode.Should().Be(HttpStatusCode.Created);

        var resposta = await _staff.PatchAsJsonAsync($"/api/v1/produtos/{produto}/modulos/{produto}.CORE", new { nome = "Novo", ordem = 7 }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LerAsync($"{produto}.CORE")).Should().Be(("Novo", 7));
    }

    [Fact]
    public async Task Editar_Inexistente_404_ENomeInvalido_400()
    {
        var produto = await CriarProdutoAsync();

        var inexistente = await _staff.PatchAsJsonAsync($"/api/v1/produtos/{produto}/modulos/{produto}.NADA", new { nome = "x", ordem = 1 }, Ct);
        (await PostarAsync(produto, $"{produto}.CORE")).StatusCode.Should().Be(HttpStatusCode.Created);
        var invalido = await _staff.PatchAsJsonAsync($"/api/v1/produtos/{produto}/modulos/{produto}.CORE", new { nome = "", ordem = 0 }, Ct);

        inexistente.StatusCode.Should().Be(HttpStatusCode.NotFound);
        invalido.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Criar_NaoEntraEmPlanoNemGeraEvento()
    {
        var produto = await CriarProdutoAsync();
        var antes = await factory.ConsultarAsync<long>("select count(*) from comum.\"OutboxMensagem\"");
        var planosAntes = await factory.ConsultarAsync<long>("select count(*) from gestao.\"PlanoModulo\"");

        (await PostarAsync(produto, $"{produto}.CORE")).StatusCode.Should().Be(HttpStatusCode.Created);

        (await factory.ConsultarAsync<long>("select count(*) from comum.\"OutboxMensagem\"")).Should().Be(antes);
        (await factory.ConsultarAsync<long>("select count(*) from gestao.\"PlanoModulo\"")).Should().Be(planosAntes);
    }

    [Fact]
    public async Task SemStaff_401()
    {
        using var anonimo = factory.CreateClient();

        (await anonimo.PostAsJsonAsync("/api/v1/produtos/CRM/modulos", new { codigo = "CRM.X", nome = "x", ordem = 9 }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

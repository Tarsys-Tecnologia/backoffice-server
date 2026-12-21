using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Planos;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// Um produto criado pela API (spec do catálogo dinâmico) funciona na Gestão sem mexer em código: planos, preços, licenças,
/// definições de parâmetro, e o Backoffice continua fora das regras de produto.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProdutoNovoGestaoTests(BackofficeFactory factory)
{
    private readonly CenarioPlanos _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Produto novo (código e prefixo únicos) com o módulo <c>{código}.CORE</c>; devolve o código.</summary>
    private async Task<string> ProdutoComCoreAsync()
    {
        var codigo = $"P{Guid.NewGuid():N}"[..9].ToUpperInvariant();
        (await _cenario.Staff.PostAsJsonAsync("/api/v1/produtos", new { codigo, nome = "Produto novo", prefixoModulo = $"{codigo}." }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await _cenario.Staff.PostAsJsonAsync($"/api/v1/produtos/{codigo}/modulos", new { codigo = $"{codigo}.CORE", nome = "Núcleo", ordem = 1 }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        return codigo;
    }

    private Task<CenarioPlanos.PlanoTeste> PlanoAsync(string produto) =>
        _cenario.PlanoAsync(produto, [$"{produto}.CORE"], codigo: CenarioPlanos.CodigoNovo("NOVO"));

    [Fact]
    public async Task Plano_NoProdutoNovo_201()
    {
        var produto = await ProdutoComCoreAsync();

        var plano = await PlanoAsync(produto);

        using var detalhe = await _cenario.DetalhePlanoAsync(plano.Id);
        detalhe.RootElement.GetProperty("produto").GetString().Should().Be(produto);
        (await _cenario.Staff.GetStringAsync($"/api/v1/planos?produto={produto}", Ct)).Should().Contain(plano.Codigo);
    }

    [Fact]
    public async Task Preco_NoProdutoNovo_Aceito()
    {
        var produto = await ProdutoComCoreAsync();
        var plano = await PlanoAsync(produto);
        var versao = await _cenario.VersaoPlanoAsync(plano.Id);

        var precoPlano = await _cenario.Staff.PutAsJsonAsync($"/api/v1/planos/{plano.Id}/preco", new { precoMensal = 9900, versao }, Ct);
        var extras = await _cenario.Staff.PutAsJsonAsync($"/api/v1/produtos/{produto}/precos-extras",
            new { itens = new object[] { new { tipo = "Limite", item = "MaxUsuarios", precoUnitario = 1500 } }, versao = (string?)null }, Ct);

        precoPlano.StatusCode.Should().Be(HttpStatusCode.NoContent, await precoPlano.Content.ReadAsStringAsync(Ct));
        extras.StatusCode.Should().Be(HttpStatusCode.NoContent, await extras.Content.ReadAsStringAsync(Ct));
        (await _cenario.Staff.GetAsync($"/api/v1/produtos/{produto}/precos-extras", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Licenca_NoProdutoNovo_201()
    {
        var produto = await ProdutoComCoreAsync();
        var plano = await PlanoAsync(produto);
        var empresa = await _cenario.Identidades.EmpresaAsync();

        await _cenario.LicencaAsync(empresa.Id, plano);

        (await _cenario.LicencaLidaAsync(empresa.Id, produto)).GetProperty("plano").GetString().Should().Be(plano.Codigo);
    }

    [Fact]
    public async Task DefinicaoParametro_NoModuloNovo_ChaveComPrefixoMinusculo()
    {
        var produto = await ProdutoComCoreAsync();
        var parametros = new CenarioParametros(_cenario);
        var chave = CenarioParametros.ChaveNova(produto.ToLowerInvariant());

        var criada = await parametros.CriarAsync(chave, $"{produto}.CORE");
        var chaveDeOutroProduto = await parametros.CriarAsync(CenarioParametros.ChaveNova("crm.x"), $"{produto}.CORE");

        criada.StatusCode.Should().Be(HttpStatusCode.Created, await criada.Content.ReadAsStringAsync(Ct));
        chaveDeOutroProduto.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _cenario.Staff.GetStringAsync($"/api/v1/parametros?produto={produto}", Ct)).Should().Contain(chave);
    }

    [Fact]
    public async Task ListarPlanos_ProdutoDesconhecido_400ProdutoDesconhecido()
    {
        var resposta = await _cenario.Staff.GetAsync("/api/v1/planos?produto=NAOEXISTE", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await CenarioPlanos.JsonAsync(resposta);
        json.RootElement.GetProperty("errors").GetProperty("produto")[0].GetString().Should().Be("Produto desconhecido.");
    }

    [Fact]
    public async Task DefinicaoParametro_ModuloBackofficeAuth_Recusada()
    {
        var resposta = await new CenarioParametros(_cenario).CriarAsync(CenarioParametros.ChaveNova("auth.x"), "BACKOFFICE.AUTH");

        resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CenarioPlanos.CodigoErroAsync(resposta)).Should().Be("REGRA_NEGOCIO");
    }

    [Fact]
    public async Task ValorParametroAuth_NaEmpresa_NaoAvisaProduto()
    {
        var crm = await _cenario.PlanoAsync("CRM", ["CRM.CORE"]);
        var bot = await _cenario.PlanoAsync("TARSYSBOT", ["BOT.CORE"]);
        var empresa = await _cenario.EmpresaAsync(crm, bot);
        var antes = await factory.ConsultarAsync<long>($"select count(*) from comum.\"OutboxMensagem\" where \"EmpresaId\" = '{empresa.Id}'");

        var resposta = await new CenarioParametros(_cenario).ValorNaEmpresaAsync("auth.sessao.colaborador.ociosoMinutos", empresa.Id, 60);

        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, await resposta.Content.ReadAsStringAsync(Ct));
        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"OutboxMensagem\" where \"EmpresaId\" = '{empresa.Id}'"))
            .Should().Be(antes, "parâmetro do Backoffice não avisa nenhum produto");
    }
}

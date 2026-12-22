using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Planos;
using Tarsys.Backoffice.IntegrationTests.Suporte;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// Um produto criado pela API (spec do catálogo dinâmico) funciona na Identidade sem mexer em código: acessos de cliente,
/// sessão de suporte e o destino do <c>AcessoRevogado</c>. O BACKOFFICE continua fora das regras de cliente.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProdutoNovoIdentidadeTests(BackofficeFactory factory)
{
    private readonly CenarioPlanos _planos = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Produto novo com o módulo <c>{código}.CORE</c>, um plano e uma empresa com licença dele.</summary>
    private async Task<(string Produto, Identidades.EmpresaTeste Empresa)> EmpresaComProdutoNovoAsync()
    {
        var codigo = $"P{Guid.NewGuid():N}"[..9].ToUpperInvariant();
        (await _planos.Staff.PostAsJsonAsync("/api/v1/produtos", new { codigo, nome = "Produto novo", prefixoModulo = $"{codigo}." }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await _planos.Staff.PostAsJsonAsync($"/api/v1/produtos/{codigo}/modulos", new { codigo = $"{codigo}.CORE", nome = "Núcleo", ordem = 1 }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        var plano = await _planos.PlanoAsync(codigo, [$"{codigo}.CORE"], codigo: CenarioPlanos.CodigoNovo("NOVO"));
        return (codigo, await _planos.EmpresaAsync(plano));
    }

    private Task<HttpResponseMessage> CriarAdministradorAsync(Guid empresaId, string[] produtos)
    {
        var usuario = $"adm{Guid.NewGuid():N}"[..12];
        return _planos.Staff.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/acessos",
            new { nome = "Dono", usuario, email = $"{usuario}@exemplo.test", cargo = "Administrador", unidades = Array.Empty<Guid>(), produtos }, Ct);
    }

    [Fact]
    public async Task AcessoCliente_ComProdutoNovo_Criado()
    {
        var (produto, empresa) = await EmpresaComProdutoNovoAsync();

        var resposta = await CriarAdministradorAsync(empresa.Id, []);

        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        using var criado = await CenarioPlanos.JsonAsync(resposta);
        using var detalhe = await CenarioPlanos.JsonAsync(
            await _planos.Staff.GetAsync($"/api/v1/empresas/{empresa.Id}/acessos/{criado.RootElement.GetProperty("id").GetGuid()}", Ct));
        detalhe.RootElement.GetProperty("produtos").EnumerateArray().Select(p => p.GetString()).Should().Equal(produto);
    }

    [Fact]
    public async Task AcessoCliente_ProdutoInexistente_Recusado()
    {
        var (_, empresa) = await EmpresaComProdutoNovoAsync();

        var resposta = await CriarAdministradorAsync(empresa.Id, ["NAOEXISTE"]);

        resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CenarioPlanos.CodigoErroAsync(resposta)).Should().Be("REGRA_NEGOCIO");
    }

    [Fact]
    public async Task AbrirSuporte_NoProdutoNovo_201()
    {
        var (produto, empresa) = await EmpresaComProdutoNovoAsync();
        var suporte = new CenarioSuporte(factory);
        var staff = await suporte.StaffAsync();

        var resposta = await CenarioSuporte.AbrirAsync(staff.Api, empresa.Id, produto);

        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await CenarioSuporte.JsonAsync(resposta);
        json.RootElement.GetProperty("produto").GetString().Should().Be(produto);
        json.RootElement.GetProperty("urlEntrada").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null, "não há rota configurada para o produto novo");
    }

    [Fact]
    public async Task AbrirSuporte_ProdutoBackoffice_400Validacao()
    {
        var (_, empresa) = await EmpresaComProdutoNovoAsync();
        var staff = await new CenarioSuporte(factory).StaffAsync();

        var resposta = await CenarioSuporte.AbrirAsync(staff.Api, empresa.Id, "BACKOFFICE");

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CenarioSuporte.CodigoAsync(resposta)).Should().Be("VALIDACAO");
    }

    [Fact]
    public async Task AcessoRevogado_ProdutoNovo_DestinadoAoProduto()
    {
        var (produto, empresa) = await EmpresaComProdutoNovoAsync();
        var criado = await CriarAdministradorAsync(empresa.Id, []);
        using var json = await CenarioPlanos.JsonAsync(criado);
        var acessoId = json.RootElement.GetProperty("id").GetGuid();

        (await _planos.Staff.PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{acessoId}/desativar", null, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"OutboxMensagem\" where \"EventType\" = 'AcessoRevogado' and \"Destino\" = '{produto}' and \"Conteudo\" like '%{acessoId}%'"))
            .Should().Be(1);
    }
}

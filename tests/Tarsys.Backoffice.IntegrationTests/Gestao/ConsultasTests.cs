using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Gestao;

/// <summary>US4 (spec 002): lista e detalhe das empresas, produtos.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ConsultasTests(BackofficeFactory factory)
{
    private readonly HttpClient _cliente = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));

    private async Task<Guid> CriarAsync(string codigo, string nome, params string[] unidades)
    {
        var resposta = await _cliente.PostAsJsonAsync("/api/v1/empresas", new
        {
            codigo,
            nome,
            nomeFantasia = $"{nome} Fantasia",
            documento = "11222333000181",
            contato = new { nome = "Maria", email = "maria@exemplo.test", telefone = "+5563999990000" },
            segmento = "Varejo",
            unidades = unidades.Select(u => new { nome = u }).ToArray(),
        }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var json = await JsonAsync(resposta);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Listar_BuscaPorParteDoNomeOuDoCodigo_PaginadaOrdenadaPorNome()
    {
        var marca = Guid.NewGuid().ToString("N")[..8];
        var codigoB = $"B{marca}".ToUpperInvariant();
        await CriarAsync($"A{marca}", $"Consulta {marca} Alfa", "Loja 1", "Loja 2");
        await CriarAsync(codigoB, $"Consulta {marca} Beta", "Loja 1");

        using var pagina = await JsonAsync(await _cliente.GetAsync($"/api/v1/empresas?busca=consulta%20{marca}", Ct));
        var raiz = pagina.RootElement;
        raiz.GetProperty("total").GetInt32().Should().Be(2);
        raiz.GetProperty("pagina").GetInt32().Should().Be(1);
        raiz.GetProperty("tamanhoPagina").GetInt32().Should().Be(20);
        var itens = raiz.GetProperty("itens").EnumerateArray().ToList();
        itens.Select(i => i.GetProperty("nome").GetString()).Should().Equal($"Consulta {marca} Alfa", $"Consulta {marca} Beta");
        itens[0].GetProperty("unidadesAtivas").GetInt32().Should().Be(2);
        itens[0].GetProperty("status").GetString().Should().Be("Ativa");
        itens[0].GetProperty("nomeFantasia").GetString().Should().Be($"Consulta {marca} Alfa Fantasia");

        using var porCodigo = await JsonAsync(await _cliente.GetAsync($"/api/v1/empresas?busca={codigoB.ToLowerInvariant()}", Ct));
        porCodigo.RootElement.GetProperty("itens").EnumerateArray().Single().GetProperty("codigo").GetString().Should().Be(codigoB);

        using var segunda = await JsonAsync(await _cliente.GetAsync($"/api/v1/empresas?busca={marca}&pagina=2&tamanhoPagina=1", Ct));
        segunda.RootElement.GetProperty("total").GetInt32().Should().Be(2);
        segunda.RootElement.GetProperty("itens").EnumerateArray().Single().GetProperty("codigo").GetString().Should().Be(codigoB);

        using var desativadas = await JsonAsync(await _cliente.GetAsync($"/api/v1/empresas?busca={marca}&status=Desativada", Ct));
        desativadas.RootElement.GetProperty("total").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Listar_CuringaNaBusca_NaoEhInterpretado()
    {
        using var pagina = await JsonAsync(await _cliente.GetAsync("/api/v1/empresas?busca=_", Ct));

        pagina.RootElement.GetProperty("total").GetInt32().Should().Be(0);
    }

    [Theory]
    [InlineData("tamanhoPagina=101")]
    [InlineData("pagina=0")]
    [InlineData("status=Apagada")]
    public async Task Listar_ParametroForaDoContrato_400Validacao(string query)
    {
        var resposta = await _cliente.GetAsync($"/api/v1/empresas?{query}", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await JsonAsync(resposta);
        json.RootElement.GetProperty("code").GetString().Should().Be("VALIDACAO");
    }

    [Fact]
    public async Task Detalhe_ComUnidadesLicencasEVersao_EAVersaoServeParaEditarALicenca()
    {
        var codigo = EmpresasTests.CodigoNovo();
        var id = await CriarAsync(codigo, "Detalhe Exemplo", "Loja Centro", "Loja Norte");
        var registro = await _cliente.PostAsJsonAsync($"/api/v1/empresas/{id}/licencas",
            new { produto = "CRM", plano = await factory.PlanoPadraoAsync("CRM", "PILOTO"), status = "Trial", validaDe = DateTimeOffset.UtcNow, validaAte = (DateTimeOffset?)null }, Ct);
        registro.StatusCode.Should().Be(HttpStatusCode.Created);

        var resposta = await _cliente.GetAsync($"/api/v1/empresas/{id}", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await JsonAsync(resposta);
        var empresa = json.RootElement;
        empresa.GetProperty("codigo").GetString().Should().Be(codigo);
        empresa.GetProperty("documento").GetString().Should().Be("11222333000181");
        empresa.GetProperty("contato").GetProperty("email").GetString().Should().Be("maria@exemplo.test");
        empresa.GetProperty("fusoHorario").GetString().Should().Be("America/Araguaina");
        empresa.GetProperty("segmento").GetString().Should().Be("Varejo");
        empresa.GetProperty("status").GetString().Should().Be("Ativa");
        empresa.GetProperty("versao").GetString().Should()
            .Be(await factory.ConsultarAsync<string>($"select xmin::text from gestao.\"Empresa\" where \"Id\" = '{id}'"));
        empresa.GetProperty("unidades").EnumerateArray().Select(u => u.GetProperty("nome").GetString())
            .Should().Equal("Loja Centro", "Loja Norte");
        var licenca = empresa.GetProperty("licencas").EnumerateArray().Single();
        licenca.GetProperty("produto").GetString().Should().Be("CRM");
        licenca.GetProperty("status").GetString().Should().Be("Trial");
        licenca.GetProperty("validaAte").ValueKind.Should().Be(JsonValueKind.Null);

        var editar = await _cliente.PutAsJsonAsync($"/api/v1/licencas/{licenca.GetProperty("id").GetGuid()}",
            new { plano = await factory.PlanoPadraoAsync("CRM", "PILOTO_2"), validaAte = (DateTimeOffset?)null, versao = licenca.GetProperty("versao").GetString() }, Ct);
        editar.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Detalhe_IdInexistente_404NaoEncontrado()
    {
        var resposta = await _cliente.GetAsync($"/api/v1/empresas/{Guid.CreateVersion7()}", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var json = await JsonAsync(resposta);
        json.RootElement.GetProperty("code").GetString().Should().Be("NAO_ENCONTRADO");
    }

    [Fact]
    public async Task Produtos_ListaOsTresComLicenciavel()
    {
        using var json = await JsonAsync(await _cliente.GetAsync("/api/v1/produtos", Ct));

        string?[] doSeed = ["BACKOFFICE", "CRM", "TARSYSBOT"];
        json.RootElement.EnumerateArray().Where(p => doSeed.Contains(p.GetProperty("codigo").GetString()))
            .Select(p => (p.GetProperty("codigo").GetString(), p.GetProperty("licenciavel").GetBoolean()))
            .Should().Equal(("BACKOFFICE", false), ("CRM", true), ("TARSYSBOT", true));
    }

    [Fact]
    public async Task Consultas_SemChave_401()
    {
        var resposta = await factory.CreateClient().GetAsync("/api/v1/empresas", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;

/// <summary>T018 (spec 005, US4; FR-016, FR-017; research R7): dados da empresa para os seletores.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class EmpresaDoAtorTests(BackofficeFactory factory)
{
    private readonly CenarioMinhaEmpresa _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Administrador_TodasAsUnidades_ProdutosLicenciados_VagasUsadas()
    {
        var b = await _cenario.MontarAsync();
        var staff = EmpresasTests.ClienteStaff(factory);
        (await staff.PostAsJsonAsync($"/api/v1/empresas/{b.A.Id}/licencas",
            new { produto = "TARSYSBOT", plano = await factory.PlanoPadraoAsync("TARSYSBOT"), status = "Trial", validaDe = DateTimeOffset.UtcNow.AddDays(-1), validaAte = (DateTimeOffset?)null }, Ct))
            .EnsureSuccessStatusCode();
        var desativado = await _cenario.Identidades.AcessoAsync(b.A, unidades: [b.A.Loja1]);
        (await staff.PostAsync($"/api/v1/empresas/{b.A.Id}/acessos/{desativado.Id}/desativar", null, Ct)).EnsureSuccessStatusCode();
        await _cenario.Identidades.AcessoAsync(b.A, unidades: [b.A.Loja1], produtos: ["CRM", "TARSYSBOT"], ativo: false);
        var http = await _cenario.ClienteAsync(b.AdminA);

        var resposta = await http.GetAsync("/api/v1/empresa", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await CenarioMinhaEmpresa.JsonAsync(resposta);
        var raiz = json.RootElement;
        raiz.GetProperty("codigo").GetString().Should().Be(b.A.Codigo);
        raiz.GetProperty("nome").GetString().Should().Be($"Empresa {b.A.Codigo}");
        raiz.GetProperty("unidades").EnumerateArray().Select(u => (u.GetProperty("id").GetGuid(), u.GetProperty("nome").GetString(), u.GetProperty("ativa").GetBoolean()))
            .Should().Equal((b.A.Loja1, "Loja 1", true), (b.A.Loja2, "Loja 2", true));
        var produtos = raiz.GetProperty("produtos").EnumerateArray()
            .ToDictionary(p => p.GetProperty("produto").GetString()!, p => (p.GetProperty("vagasUsadas").GetInt32(), p.GetProperty("vagasTotal").ValueKind));
        // CRM: Administrador, Gerente, 3 colaboradores e o pendente (o desativado não conta); Bot: só o pendente.
        produtos.Should().BeEquivalentTo(new Dictionary<string, (int, System.Text.Json.JsonValueKind)>
        {
            ["CRM"] = (6, System.Text.Json.JsonValueKind.Null),
            ["TARSYSBOT"] = (1, System.Text.Json.JsonValueKind.Null),
        });
    }

    [Fact]
    public async Task Gerente_SoAsUnidadesDele()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.GerenteA1);

        using var json = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync("/api/v1/empresa", Ct));

        json.RootElement.GetProperty("unidades").EnumerateArray().Select(u => u.GetProperty("id").GetGuid()).Should().Equal(b.A.Loja1);
        json.RootElement.GetProperty("produtos").EnumerateArray().Select(p => p.GetProperty("produto").GetString()).Should().Equal("CRM");
    }

    [Fact]
    public async Task OutraEmpresa_NaoAparece()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.AdminB);

        using var json = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync("/api/v1/empresa", Ct));

        json.RootElement.GetProperty("codigo").GetString().Should().Be(b.B.Codigo);
        json.RootElement.GetProperty("unidades").EnumerateArray().Select(u => u.GetProperty("id").GetGuid()).Should().NotContain([b.A.Loja1, b.A.Loja2]);
    }
}

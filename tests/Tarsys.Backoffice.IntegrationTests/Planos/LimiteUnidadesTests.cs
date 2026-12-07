using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>T019 (spec 007, US3; FR-020, Q6): <c>MaxUnidades</c> ao criar e ao reativar unidade, o menor entre as licenças.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LimiteUnidadesTests(BackofficeFactory factory)
{
    private static readonly string[] _soCoreCrm = ["CRM.CORE"];
    private static readonly string[] _soCoreBot = ["BOT.CORE"];
    private readonly CenarioPlanos _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Dictionary<string, int>? MaxUnidades(int? max) => max is { } m ? new() { ["MaxUnidades"] = m } : null;

    private Task<HttpResponseMessage> IncluirAsync(Guid empresaId) =>
        _cenario.Staff.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/unidades", new { nome = $"Loja {Guid.NewGuid():N}"[..16] }, Ct);

    private Task<long> AtivasAsync(Guid empresaId) =>
        factory.ConsultarAsync<long>($"select count(*) from gestao.\"Unidade\" where \"EmpresaId\" = '{empresaId}' and \"Ativa\"");

    internal static async Task DeveSerLimiteDeUnidadesAsync(HttpResponseMessage resposta)
    {
        resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await CenarioPlanos.JsonAsync(resposta);
        json.RootElement.GetProperty("code").GetString().Should().Be("LIMITE_LICENCA_ATINGIDO");
        json.RootElement.GetProperty("errors").TryGetProperty("unidades", out _).Should().BeTrue();
    }

    [Fact]
    public async Task ComAsTresAtivas_CriarEReativar422_ValeOMenorEntreAsLicencas()
    {
        var crm = await _cenario.PlanoAsync("CRM", _soCoreCrm, MaxUnidades(5));
        var bot = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot, MaxUnidades(3));
        var empresa = await _cenario.EmpresaAsync(crm, bot);
        var terceira = await IncluirAsync(empresa.Id);
        terceira.StatusCode.Should().Be(HttpStatusCode.Created, "duas lojas e a terceira cabem em 3");
        (await _cenario.Staff.PostAsync($"/api/v1/empresas/{empresa.Id}/unidades/{empresa.Loja2}/desativar", null, Ct)).EnsureSuccessStatusCode();
        (await IncluirAsync(empresa.Id)).StatusCode.Should().Be(HttpStatusCode.Created, "com uma desativada, cabe mais uma");

        await DeveSerLimiteDeUnidadesAsync(await IncluirAsync(empresa.Id));
        await DeveSerLimiteDeUnidadesAsync(await _cenario.Staff.PostAsync($"/api/v1/empresas/{empresa.Id}/unidades/{empresa.Loja2}/reativar", null, Ct));
        (await AtivasAsync(empresa.Id)).Should().Be(3);
    }

    [Fact]
    public async Task LicencaCanceladaNaoConta_ESemLimitePassa()
    {
        var crm = await _cenario.PlanoAsync("CRM", _soCoreCrm);
        var bot = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot, MaxUnidades(2));
        var empresa = await _cenario.EmpresaAsync(crm, bot);
        await DeveSerLimiteDeUnidadesAsync(await IncluirAsync(empresa.Id));

        var licencaBot = (await _cenario.LicencaLidaAsync(empresa.Id, "TARSYSBOT")).GetProperty("id").GetGuid();
        (await _cenario.Staff.PostAsync($"/api/v1/licencas/{licencaBot}/cancelar", null, Ct)).EnsureSuccessStatusCode();

        (await IncluirAsync(empresa.Id)).StatusCode.Should().Be(HttpStatusCode.Created, "a licença cancelada não limita e o CRM não tem limite");
        (await AtivasAsync(empresa.Id)).Should().Be(3);
    }
}

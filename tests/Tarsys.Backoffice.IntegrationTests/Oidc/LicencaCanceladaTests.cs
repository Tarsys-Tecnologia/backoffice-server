using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Oidc;

/// <summary>
/// T031 (spec 004, US5; FR-016, research R9): licença cancelada recusa a renovação do token daquele produto, e só dele;
/// licença suspensa ainda renova.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LicencaCanceladaTests(BackofficeFactory factory)
{
    private static readonly string[] _crmEBot = ["CRM", "TARSYSBOT"];
    private readonly Identidades _identidades = new(factory);
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Guid> LicencaAsync(Guid empresaId, string produto)
    {
        using var detalhe = JsonDocument.Parse(await _staff.GetStringAsync($"/api/v1/empresas/{empresaId}", Ct));
        return detalhe.RootElement.GetProperty("licencas").EnumerateArray()
            .Single(l => l.GetProperty("produto").GetString() == produto).GetProperty("id").GetGuid();
    }

    private static string Refresh(JsonDocument tokens) => tokens.RootElement.GetProperty("refresh_token").GetString()!;

    [Fact]
    public async Task LicencaCancelada_RenovacaoDaqueleProdutoRecusada_DoOutroSegue()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var acesso = await _identidades.AcessoAsync(empresa, produtos: _crmEBot);
        var crm = new ClienteOidc(factory);
        var bot = new ClienteOidc(factory);
        using var tokensCrm = await crm.LoginAsync("crm-web", acesso);
        using var tokensBot = await bot.LoginAsync("bot-web", acesso);

        (await _staff.PostAsync($"/api/v1/licencas/{await LicencaAsync(empresa.Id, "TARSYSBOT")}/cancelar", null, Ct)).EnsureSuccessStatusCode();

        (await bot.RenovarAsync("bot-web", Refresh(tokensBot))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await crm.RenovarAsync("crm-web", Refresh(tokensCrm))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task LicencaSuspensa_AindaRenova()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa);
        var navegador = new ClienteOidc(factory);
        using var tokens = await navegador.LoginAsync("crm-web", acesso);

        (await _staff.PostAsync($"/api/v1/licencas/{await LicencaAsync(empresa.Id, "CRM")}/suspender", null, Ct)).EnsureSuccessStatusCode();

        (await navegador.RenovarAsync("crm-web", Refresh(tokens))).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}

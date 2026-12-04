using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// T024 (spec 004, US3 cenário 2; FR-012, research R7, R13): <c>revogadoEm</c> coerente com a revogação. O validador de
/// referência do produto recusa o token emitido antes (<c>iat &lt; revogadoEm</c>) e aceita o emitido depois; o refresh
/// antigo não renova. Relógio real: o <c>iat</c> do OpenIddict e o <c>revogadoEm</c> saem do mesmo relógio do sistema.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class RevogadoEmTests(BackofficeFactory factory)
{
    private static readonly string[] _crmEBot = ["CRM", "TARSYSBOT"];
    private static readonly string[] _soCrm = ["CRM"];
    private readonly Identidades _identidades = new(factory);
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Espera virar o segundo: a revogação cai num segundo depois do <c>iat</c> do token já emitido.</summary>
    private static Task ProximoSegundoAsync() =>
        Task.Delay(TimeSpan.FromMilliseconds(1100 - DateTimeOffset.UtcNow.Millisecond), Ct);

    private Task<WebhookRecebido> RevogacaoRecebidaAsync(Guid acessoId) =>
        factory.Receptor.EsperarAsync(r => r.Url.Host == BackofficeFactory.HostCrm
                                           && r.Corpo.Contains("AcessoRevogado", StringComparison.Ordinal)
                                           && r.Corpo.Contains(acessoId.ToString(), StringComparison.Ordinal), Ct);

    private static long Iat(string accessToken) =>
        Convert.ToInt64(new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(accessToken).GetClaim("iat").Value, CultureInfo.InvariantCulture);

    [Fact]
    public async Task Desativado_TokenDeAntesRecusado_RefreshAntigoNaoRenova()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa);
        var navegador = new ClienteOidc(factory);
        using var tokens = await navegador.LoginAsync("crm-web", acesso);
        var antes = tokens.RootElement.GetProperty("access_token").GetString()!;
        var validador = new ValidadorTokenProduto(navegador, "CRM");
        (await validador.AceitaAsync(antes)).Should().BeTrue("sem revogação, o token vale");
        await ProximoSegundoAsync();

        (await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{acesso.Id}/desativar", null, Ct)).EnsureSuccessStatusCode();
        validador.Registrar(await RevogacaoRecebidaAsync(acesso.Id));

        (await validador.AceitaAsync(antes)).Should().BeFalse("iat < revogadoEm");
        (await navegador.RenovarAsync("crm-web", tokens.RootElement.GetProperty("refresh_token").GetString()!))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Alterado_TokenDeAntesRecusado_TokenDeDepoisAceitoComIatMaiorOuIgual()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var acesso = await _identidades.AcessoAsync(empresa, produtos: _crmEBot);
        var navegador = new ClienteOidc(factory);
        using var tokens = await navegador.LoginAsync("crm-web", acesso);
        var antes = tokens.RootElement.GetProperty("access_token").GetString()!;
        var validador = new ValidadorTokenProduto(navegador, "CRM");
        await ProximoSegundoAsync();

        string versao;
        using (var detalhe = JsonDocument.Parse(await _staff.GetStringAsync($"/api/v1/empresas/{empresa.Id}/acessos/{acesso.Id}", Ct)))
        {
            versao = detalhe.RootElement.GetProperty("versao").GetString()!;
        }

        (await _staff.PutAsJsonAsync($"/api/v1/empresas/{empresa.Id}/acessos/{acesso.Id}",
            new { nome = "Pessoa Alterada", cargo = "Colaborador", unidades = new[] { empresa.Loja1 }, produtos = _soCrm, versao }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var evento = await RevogacaoRecebidaAsync(acesso.Id);
        validador.Registrar(evento);
        var revogadoEm = DateTimeOffset.ParseExact(JsonNode.Parse(evento.Corpo)!["revogadoEm"]!.GetValue<string>(),
            "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

        (await validador.AceitaAsync(antes)).Should().BeFalse();
        (await navegador.RenovarAsync("crm-web", tokens.RootElement.GetProperty("refresh_token").GetString()!))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "a alteração revoga os refresh tokens");

        using var depois = await new ClienteOidc(factory).LoginAsync("crm-web", acesso);
        var novo = depois.RootElement.GetProperty("access_token").GetString()!;
        Iat(novo).Should().BeGreaterThanOrEqualTo(revogadoEm.ToUnixTimeSeconds());
        (await validador.AceitaAsync(novo)).Should().BeTrue("emitido depois da revogação");
    }
}

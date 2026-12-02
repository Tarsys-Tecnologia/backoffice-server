using System.Net;
using System.Text.Json;
using System.Web;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Oidc;

/// <summary>US5 (spec 003, T057, SC-005, FR-021): sair encerra a sessão de login e todos os produtos dela; revoke.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class SairTests(BackofficeFactory factory)
{
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<string> TokenBotAsync(ClienteOidc navegador)
    {
        var pkce = ClienteOidc.NovoPkce();
        var resposta = await navegador.TrocarCodigoAsync("bot-web", ClienteOidc.CodigoDe(await navegador.AutorizarAsync("bot-web", pkce)), pkce);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("refresh_token").GetString()!;
    }

    [Fact]
    public async Task LogoutPeloCrm_DerrubaOBotDaMesmaSessao_ERedirecionaParaOProduto()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var acesso = await _identidades.AcessoAsync(empresa, produtos: ["CRM", "TARSYSBOT"]);
        var navegador = new ClienteOidc(factory);
        using var crm = await navegador.LoginAsync("crm-web", acesso);
        var refreshBot = await TokenBotAsync(navegador);

        var sair = await navegador.Http.GetAsync("/connect/logout?id_token_hint=" + crm.RootElement.GetProperty("id_token").GetString()
            + "&post_logout_redirect_uri=" + Uri.EscapeDataString("https://crm.teste/") + "&state=fim", Ct);

        sair.StatusCode.Should().Be(HttpStatusCode.Redirect);
        sair.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be("https://crm.teste/");
        HttpUtility.ParseQueryString(sair.Headers.Location.Query)["state"].Should().Be("fim");
        (await navegador.RenovarAsync("bot-web", refreshBot)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await navegador.RenovarAsync("crm-web", crm.RootElement.GetProperty("refresh_token").GetString()!)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var sessao = JsonDocument.Parse(await navegador.Http.GetStringAsync("/api/v1/autenticacao/sessao", Ct));
        sessao.RootElement.GetProperty("autenticado").GetBoolean().Should().BeFalse();
        (await navegador.AutorizarAsync("crm-web", ClienteOidc.NovoPkce())).Headers.Location!.GetLeftPart(UriPartial.Path)
            .Should().Be(BackofficeFactory.UrlFrontLogin, "sem sessão, volta para o login");
    }

    [Fact]
    public async Task SairPeloFrontDeLogin_EncerraASessao()
    {
        var acesso = await _identidades.AcessoAsync(await _identidades.EmpresaAsync("CRM"));
        var navegador = new ClienteOidc(factory);
        using var crm = await navegador.LoginAsync("crm-web", acesso);

        (await navegador.PostAsync("/api/v1/autenticacao/sair")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await navegador.RenovarAsync("crm-web", crm.RootElement.GetProperty("refresh_token").GetString()!)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await navegador.PostAsync("/api/v1/autenticacao/sair")).StatusCode.Should().Be(HttpStatusCode.NoContent, "sair é idempotente");
    }

    [Fact]
    public async Task Revoke_DoRefresh_ImpedeARenovacao()
    {
        var acesso = await _identidades.AcessoAsync(await _identidades.EmpresaAsync("CRM"));
        var navegador = new ClienteOidc(factory);
        using var crm = await navegador.LoginAsync("crm-web", acesso);
        var refresh = crm.RootElement.GetProperty("refresh_token").GetString()!;

        var revogado = await navegador.Http.PostAsync("/connect/revoke", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "crm-web",
            ["token"] = refresh,
            ["token_type_hint"] = "refresh_token",
        }), Ct);

        revogado.StatusCode.Should().Be(HttpStatusCode.OK);
        (await navegador.RenovarAsync("crm-web", refresh)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}

/// <summary>Limpeza diária dos tokens e autorizações OIDC que já não valem (research R3).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LimpezaOidcTests(BackofficeFactory factory)
{
    [Fact]
    public async Task Limpar_RemoveOsTokensRevogadosAntigos_EMantemOsValidos()
    {
        var identidades = new Identidades(factory);
        var acesso = await identidades.AcessoAsync(await identidades.EmpresaAsync("CRM"));
        var navegador = new ClienteOidc(factory);
        using var primeiro = await navegador.LoginAsync("crm-web", acesso);
        await navegador.RenovarAsync("crm-web", primeiro.RootElement.GetProperty("refresh_token").GetString()!);
        var sub = acesso.Id.ToString();
        var antes = await factory.ConsultarAsync<long>($"select count(*) from identidade.\"OidcToken\" where \"Subject\" = '{sub}'");

        await Tarsys.Backoffice.Api.Seguranca.Oidc.LimpezaOidc.LimparAsync(factory.Services, DateTimeOffset.UtcNow.AddMinutes(1), TestContext.Current.CancellationToken);

        var depois = await factory.ConsultarAsync<long>($"select count(*) from identidade.\"OidcToken\" where \"Subject\" = '{sub}'");
        depois.Should().BeLessThan(antes, "o código usado e o refresh já trocado saem");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"OidcToken\" where \"Subject\" = '{sub}' and \"Status\" = 'valid' and \"Type\" like '%refresh_token'"))
            .Should().Be(1, "o refresh atual continua");
    }
}

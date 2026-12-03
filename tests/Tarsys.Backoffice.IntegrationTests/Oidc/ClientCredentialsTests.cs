using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Oidc;

/// <summary>
/// US8 (spec 003, T073): os servidores do CRM e do Bot pegam token do Backoffice com a própria credencial
/// (client credentials): <c>aud = BACKOFFICE</c>, escopo <c>backoffice.configuracao</c>, sem <c>tenant_id</c>.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ClientCredentialsTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<HttpResponseMessage> PedirAsync(string cliente, string segredo, string? escopo = "backoffice.configuracao")
    {
        var campos = new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = cliente,
            ["client_secret"] = segredo,
        };
        if (escopo is not null)
        {
            campos["scope"] = escopo;
        }

        return await new ClienteOidc(factory).Http.PostAsync("/connect/token", new FormUrlEncodedContent(campos), Ct);
    }

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));

    [Theory]
    [InlineData("crm-api", BackofficeFactory.SegredoCrmApiTeste)]
    [InlineData("bot-api", BackofficeFactory.SegredoBotApiTeste)]
    public async Task CredencialCerta_TokenDoBackofficeComEscopoDeConfiguracao_SemTenantNemPessoa(string cliente, string segredo)
    {
        var resposta = await PedirAsync(cliente, segredo);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await JsonAsync(resposta);
        json.RootElement.TryGetProperty("refresh_token", out _).Should().BeFalse("serviço pede outro token quando este vence");
        var validacao = await new ClienteOidc(factory).ValidarComJwksAsync(json.RootElement.GetProperty("access_token").GetString()!, "BACKOFFICE");
        validacao.IsValid.Should().BeTrue(validacao.Exception?.Message);
        var claims = validacao.Claims;
        claims["sub"].Should().Be(cliente);
        claims["scope"].ToString().Should().Contain("backoffice.configuracao");
        claims.Should().NotContainKey("tenant_id").And.NotContainKey("pessoa_id").And.NotContainKey("cargo").And.NotContainKey("unidades");
        var validade = (DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(claims["exp"], System.Globalization.CultureInfo.InvariantCulture))
                        - DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(claims["iat"], System.Globalization.CultureInfo.InvariantCulture))).TotalMinutes;
        validade.Should().Be(10, "auth.tokenAcesso.minutos do sistema");
    }

    [Fact]
    public async Task SemEscopo_RecebeODeConfiguracao()
    {
        var resposta = await PedirAsync("crm-api", BackofficeFactory.SegredoCrmApiTeste, escopo: null);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await JsonAsync(resposta);
        var validacao = await new ClienteOidc(factory).ValidarComJwksAsync(json.RootElement.GetProperty("access_token").GetString()!, "BACKOFFICE");
        validacao.Claims["scope"].ToString().Should().Contain("backoffice.configuracao");
    }

    [Fact]
    public async Task SegredoErrado_InvalidClient()
    {
        var resposta = await PedirAsync("crm-api", "segredo-errado");

        ((int)resposta.StatusCode).Should().BeOneOf(400, 401);
        using var json = await JsonAsync(resposta);
        json.RootElement.GetProperty("error").GetString().Should().Be("invalid_client");
    }

    [Fact]
    public async Task EscopoNaoLiberado_Recusado()
    {
        var resposta = await PedirAsync("crm-api", BackofficeFactory.SegredoCrmApiTeste, "crm");

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await JsonAsync(resposta);
        // O OpenIddict recusa escopo sem permissão do cliente com invalid_request (não invalid_scope).
        json.RootElement.GetProperty("error").GetString().Should().BeOneOf("invalid_request", "invalid_scope");
    }

    [Fact]
    public async Task ClientePublico_NaoUsaClientCredentials()
    {
        var resposta = await PedirAsync("crm-web", "qualquer");

        resposta.StatusCode.Should().NotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TokenDeServico_NaoAbreAApiDoStaff()
    {
        using var json = await JsonAsync(await PedirAsync("crm-api", BackofficeFactory.SegredoCrmApiTeste));
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("access_token").GetString());

        (await http.GetAsync("/api/v1/empresas", Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}

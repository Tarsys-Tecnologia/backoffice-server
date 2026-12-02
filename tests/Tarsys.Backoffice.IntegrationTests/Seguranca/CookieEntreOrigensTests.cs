using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Seguranca;

/// <summary>
/// FR-011a (spec 003, T065): só em Staging o front de login pode estar em outra origem (CORS com credenciais para
/// <c>Cors:Origens</c> e cookies <c>SameSite=None; Secure</c>). Em Production nada disso abre.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class CookieEntreOrigensTests(BackofficeFactory factory)
{
    private const string _outraOrigem = "https://malicioso.teste";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> PreRequisicaoAsync(HttpClient http, string origem)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Options, "/api/v1/autenticacao/entrar");
        pedido.Headers.Add("Origin", origem);
        pedido.Headers.Add("Access-Control-Request-Method", "POST");
        pedido.Headers.Add("Access-Control-Request-Headers", "content-type,x-csrf-token");
        return await http.SendAsync(pedido, Ct);
    }

    private static async Task<HttpResponseMessage> SessaoAsync(HttpClient http, string origem)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Get, "/api/v1/autenticacao/sessao");
        pedido.Headers.Add("Origin", origem);
        return await http.SendAsync(pedido, Ct);
    }

    private static HttpClient Cliente(WebApplicationFactory<Program> host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });

    private static string Valor(HttpResponseMessage resposta, string cabecalho) =>
        resposta.Headers.TryGetValues(cabecalho, out var valores) ? string.Join(',', valores) : string.Empty;

    [Fact]
    public async Task Staging_OrigemConfigurada_CorsComCredenciais_ECookiesSameSiteNone()
    {
        await using var host = factory.WithWebHostBuilder(BackofficeFactory.ComoStaging);
        var http = Cliente(host);

        var pre = await PreRequisicaoAsync(http, BackofficeFactory.OrigemFrontTeste);
        Valor(pre, "Access-Control-Allow-Origin").Should().Be(BackofficeFactory.OrigemFrontTeste);
        Valor(pre, "Access-Control-Allow-Credentials").Should().Be("true");
        Valor(pre, "Access-Control-Allow-Headers").ToLowerInvariant().Should().Contain("x-csrf-token");

        var sessao = await SessaoAsync(http, BackofficeFactory.OrigemFrontTeste);
        sessao.StatusCode.Should().Be(HttpStatusCode.OK);
        Valor(sessao, "Access-Control-Allow-Credentials").Should().Be("true");
        var csrf = sessao.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("tarsys.csrf=", StringComparison.Ordinal)).ToLowerInvariant();
        csrf.Should().Contain("samesite=none").And.Contain("secure");
    }

    [Fact]
    public async Task Staging_OutraOrigem_Recusada()
    {
        await using var host = factory.WithWebHostBuilder(BackofficeFactory.ComoStaging);

        var pre = await PreRequisicaoAsync(Cliente(host), _outraOrigem);

        Valor(pre, "Access-Control-Allow-Origin").Should().BeEmpty();
    }

    [Fact]
    public async Task Staging_CookieDeSessao_SameSiteNoneSecure()
    {
        await using var host = factory.WithWebHostBuilder(BackofficeFactory.ComoStaging);
        var identidades = new Identidades(factory);
        var acesso = await identidades.AcessoAsync(await identidades.EmpresaAsync("CRM"));

        var entrar = await new ClienteOidc(host, factory.Mailpit).EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha);

        entrar.StatusCode.Should().Be(HttpStatusCode.OK);
        var cookie = entrar.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("tarsys.sessao=", StringComparison.Ordinal)).ToLowerInvariant();
        cookie.Should().Contain("samesite=none").And.Contain("secure").And.Contain("httponly");
    }

    [Fact]
    public async Task Producao_ApiDeAutenticacao_SemCorsNenhum_ECookiesLax()
    {
        await using var host = factory.WithWebHostBuilder(BackofficeFactory.ComoProducao);
        var http = Cliente(host);

        var pre = await PreRequisicaoAsync(http, BackofficeFactory.OrigemFrontTeste);
        pre.Headers.Should().NotContain(h => h.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase),
            "em Production o front de login está no mesmo host");

        var sessao = await SessaoAsync(http, BackofficeFactory.OrigemFrontTeste);
        sessao.Headers.Should().NotContain(h => h.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
        var csrf = sessao.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("tarsys.csrf=", StringComparison.Ordinal)).ToLowerInvariant();
        csrf.Should().NotContain("samesite=none");
    }
}

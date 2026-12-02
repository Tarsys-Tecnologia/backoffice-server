using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Identidade;

/// <summary>T027 (spec 003, FR-010, FR-011): sessão, CSRF e flags dos cookies.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class CsrfECookiesTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sessao_SemLogin_DevolveCsrfENaoAutenticado()
    {
        var resposta = await new ClienteOidc(factory).Http.GetAsync("/api/v1/autenticacao/sessao", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("autenticado").GetBoolean().Should().BeFalse();
        json.RootElement.GetProperty("etapa").ValueKind.Should().Be(JsonValueKind.Null);
        json.RootElement.GetProperty("csrf").GetString().Should().NotBeNullOrEmpty();
        string.Join(';', resposta.Headers.GetValues("Set-Cookie")).Should().Contain("tarsys.csrf=");
    }

    [Fact]
    public async Task Entrar_SemCsrf_400ValidacaoComErrorsCsrf()
    {
        var resposta = await new ClienteOidc(factory).PostAsync("/api/v1/autenticacao/entrar",
            new { codigoEmpresa = "exemplo", usuario = "joana", senha = "x" }, comCsrf: false);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("code").GetString().Should().Be("VALIDACAO");
        json.RootElement.GetProperty("errors").TryGetProperty("csrf", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Entrar_CookieDeSessaoHttpOnlySecureLax_ESessaoMostraQuemEsta()
    {
        var identidades = new Identidades(factory);
        var acesso = await identidades.AcessoAsync(await identidades.EmpresaAsync("CRM"));
        var navegador = new ClienteOidc(factory);

        var entrar = await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha);

        var cookie = entrar.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("tarsys.sessao=", StringComparison.Ordinal)).ToLowerInvariant();
        cookie.Should().Contain("httponly").And.Contain("secure").And.Contain("samesite=lax").And.Contain("path=/");
        using var sessao = JsonDocument.Parse(await navegador.Http.GetStringAsync("/api/v1/autenticacao/sessao", Ct));
        sessao.RootElement.GetProperty("autenticado").GetBoolean().Should().BeTrue();
        sessao.RootElement.GetProperty("usuario").GetString().Should().Be(acesso.Usuario);
        sessao.RootElement.GetProperty("codigoEmpresa").GetString().Should().Be(acesso.Codigo);
    }

    [Fact]
    public async Task Entrar_CredenciaisErradas_401CredenciaisInvalidasSemCookieDeSessao()
    {
        var resposta = await new ClienteOidc(factory).EntrarAsync("naoexiste", "joana", "qualquer");

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("code").GetString().Should().Be("CREDENCIAIS_INVALIDAS");
        (resposta.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.StartsWith("tarsys.sessao=", StringComparison.Ordinal)))
            .Should().BeFalse();
    }
}

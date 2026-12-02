using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Seguranca;

/// <summary>
/// US7-2 (spec 003, T063, FR-026, FR-028): limite por IP em <c>entrar</c> e em <c>/connect/token</c>, IP encaminhado só
/// de proxy confiável e hosts aceitos por ambiente.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LimiteTentativasTests(BackofficeFactory factory)
{
    private const string _proxy = "10.20.0.5";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> ComLimiteDe3() => factory.WithWebHostBuilder(b =>
    {
        b.UseSetting("LimiteTentativas:Entrar", "3");
        b.UseSetting("LimiteTentativas:Token", "3");
        b.UseSetting("Proxy:RedesConfiaveis:0", "10.20.0.0/16");
    });

    private static async Task<HttpResponseMessage> EntrarAsync(ClienteOidc navegador, string ipConexao, string? encaminhadoPara = null)
    {
        var csrf = await navegador.CsrfAsync();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/v1/autenticacao/entrar")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { codigoEmpresa = "ZZZNAOEXISTE", usuario = "joana", senha = "qualquer coisa" }),
        };
        pedido.Headers.Add("X-CSRF-TOKEN", csrf);
        pedido.Headers.Add(IpDaConexaoDeTeste.Cabecalho, ipConexao);
        if (encaminhadoPara is not null)
        {
            pedido.Headers.Add("X-Forwarded-For", encaminhadoPara);
        }

        return await navegador.Http.SendAsync(pedido, Ct);
    }

    private static async Task DeveSer429Async(HttpResponseMessage resposta)
    {
        resposta.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        resposta.Headers.RetryAfter.Should().NotBeNull("o front mostra quanto falta");
        resposta.Headers.RetryAfter!.Delta!.Value.TotalSeconds.Should().BePositive();
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("code").GetString().Should().Be("MUITAS_TENTATIVAS");
    }

    [Fact]
    public async Task Entrar_AcimaDoLimiteDoIp_429ComRetryAfter_EOutroIpSegue()
    {
        await using var host = ComLimiteDe3();
        var navegador = new ClienteOidc(host, factory.Mailpit);

        for (var i = 0; i < 3; i++)
        {
            (await EntrarAsync(navegador, "203.0.113.10")).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"tentativa {i + 1}");
        }

        await DeveSer429Async(await EntrarAsync(navegador, "203.0.113.10"));
        (await EntrarAsync(navegador, "203.0.113.11")).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "o limite é por IP");
    }

    [Fact]
    public async Task ViaProxyConfiavel_ValeOIpEncaminhado()
    {
        await using var host = ComLimiteDe3();
        var navegador = new ClienteOidc(host, factory.Mailpit);

        for (var i = 0; i < 3; i++)
        {
            (await EntrarAsync(navegador, _proxy, "198.51.100.20")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        await DeveSer429Async(await EntrarAsync(navegador, _proxy, "198.51.100.20"));
        (await EntrarAsync(navegador, _proxy, "198.51.100.21")).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized, "atrás do proxy, cada cliente tem o seu limite");
        (await factory.ConsultarAsync<long>(
                "select count(*) from identidade.\"RegistroAutenticacao\" where \"Ip\" = '198.51.100.21'"))
            .Should().BeGreaterThan(0, "o registro guarda o IP do cliente, não o do proxy");
    }

    [Fact]
    public async Task ForaDoProxyConfiavel_XForwardedForEIgnorado()
    {
        await using var host = ComLimiteDe3();
        var navegador = new ClienteOidc(host, factory.Mailpit);

        for (var i = 0; i < 3; i++)
        {
            (await EntrarAsync(navegador, "203.0.113.30", $"198.51.100.{100 + i}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        await DeveSer429Async(await EntrarAsync(navegador, "203.0.113.30", "198.51.100.200"));
    }

    [Fact]
    public async Task SemProxyConfigurado_XForwardedForEIgnorado()
    {
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("LimiteTentativas:Entrar", "3"));
        var navegador = new ClienteOidc(host, factory.Mailpit);

        for (var i = 0; i < 3; i++)
        {
            await EntrarAsync(navegador, "203.0.113.40", $"198.51.100.{100 + i}");
        }

        await DeveSer429Async(await EntrarAsync(navegador, "203.0.113.40", "198.51.100.200"));
    }

    [Fact]
    public async Task Token_AcimaDoLimiteDoIp_429()
    {
        await using var host = ComLimiteDe3();
        var http = new ClienteOidc(host, factory.Mailpit).Http;

        async Task<HttpResponseMessage> PedirAsync()
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Post, "/connect/token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["client_id"] = "crm-web",
                    ["refresh_token"] = "nao-existe",
                }),
            };
            pedido.Headers.Add(IpDaConexaoDeTeste.Cabecalho, "203.0.113.50");
            return await http.SendAsync(pedido, Ct);
        }

        for (var i = 0; i < 3; i++)
        {
            (await PedirAsync()).StatusCode.Should().Be(HttpStatusCode.BadRequest, "token inválido, mas dentro do limite");
        }

        await DeveSer429Async(await PedirAsync());
    }

    [Fact]
    public async Task HostForaDoAllowedHosts_400()
    {
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("AllowedHosts", "localhost;login.teste"));
        var http = host.CreateClient();
        using var pedido = new HttpRequestMessage(HttpMethod.Get, "/health");
        pedido.Headers.Host = "malicioso.teste";

        (await http.SendAsync(pedido, Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await http.GetAsync("/health", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Producao_SemAllowedHostsRestrito_NaoSobe()
    {
        await using var host = factory.WithWebHostBuilder(b =>
        {
            BackofficeFactory.ComoProducao(b);
            b.UseSetting("AllowedHosts", "*");
        });

        var subir = () => host.CreateClient();

        subir.Should().Throw<InvalidOperationException>().WithMessage("*AllowedHosts*");
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Seguranca;

/// <summary>T046 (spec 003, FR-029, SC-007): a API do staff com o token do Backoffice; a chave só fora de Production.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class AcessoStaffTests(BackofficeFactory factory)
{
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpStatusCode> ProdutosAsync(HttpClient http, string? bearer = null, string? chave = null)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Get, "/api/v1/produtos");
        if (bearer is not null)
        {
            pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (chave is not null)
        {
            pedido.Headers.Add("X-Chave-Staff", chave);
        }

        return (await http.SendAsync(pedido, Ct)).StatusCode;
    }

    private static string AccessToken(JsonDocument tokens) => tokens.RootElement.GetProperty("access_token").GetString()!;

    [Fact]
    public async Task Staff_EntraPeloPainelComCodigo_ETokenAbreAApiDoStaff()
    {
        var staff = await _identidades.AcessoAsync(Identidades.Tarsys, Cargo.StaffTarsys, produtos: ["BACKOFFICE"]);
        var navegador = new ClienteOidc(factory);

        using var tokens = await navegador.LoginComCodigoAsync("backoffice-web", staff);

        (await ProdutosAsync(navegador.Http, bearer: AccessToken(tokens))).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TokenDeOutroCargoOuDeOutroCliente_403_SemNada_401()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var admin = await _identidades.AcessoAsync(empresa, Cargo.Administrador);
        var colaborador = await _identidades.AcessoAsync(empresa);
        var navegadorAdmin = new ClienteOidc(factory);
        using var tokenConta = await navegadorAdmin.LoginComCodigoAsync("conta-web", admin);
        var navegadorColaborador = new ClienteOidc(factory);
        using var tokenCrm = await navegadorColaborador.LoginAsync("crm-web", colaborador);

        (await ProdutosAsync(navegadorAdmin.Http, bearer: AccessToken(tokenConta))).Should().Be(HttpStatusCode.Forbidden);
        (await ProdutosAsync(navegadorColaborador.Http, bearer: AccessToken(tokenCrm))).Should().Be(HttpStatusCode.Forbidden);
        (await ProdutosAsync(navegadorAdmin.Http)).Should().Be(HttpStatusCode.Unauthorized);
        (await ProdutosAsync(navegadorAdmin.Http, bearer: "nao-e-um-token")).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ForaDeProducao_ChaveAindaVale_ComAvisoNoLogSemAChave()
    {
        var http = new ClienteOidc(factory).Http;

        (await ProdutosAsync(http, chave: BackofficeFactory.ChaveStaffTeste)).Should().Be(HttpStatusCode.OK);

        factory.Logs.Eventos.Should().Contain(e => e.MessageTemplate.Text.Contains("Chave provisória do staff usada", StringComparison.Ordinal));
        factory.Logs.TextoCompleto().Should().NotContain(BackofficeFactory.ChaveStaffTeste);
    }

    [Fact]
    public async Task EmProducao_ChaveRecusada_TokenDoStaffAceito()
    {
        await using var producao = factory.WithWebHostBuilder(BackofficeFactory.ComoProducao);
        var staff = await _identidades.AcessoAsync(Identidades.Tarsys, Cargo.StaffTarsys, produtos: ["BACKOFFICE"]);
        var navegador = new ClienteOidc(producao, factory.Mailpit);

        (await ProdutosAsync(navegador.Http, chave: BackofficeFactory.ChaveStaffTeste)).Should().Be(HttpStatusCode.Unauthorized);
        using var tokens = await navegador.LoginComCodigoAsync("backoffice-web", staff);
        (await ProdutosAsync(navegador.Http, bearer: AccessToken(tokens))).Should().Be(HttpStatusCode.OK);
    }
}

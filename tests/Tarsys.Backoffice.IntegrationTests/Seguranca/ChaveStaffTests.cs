using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Seguranca;

/// <summary>US5 (spec 002): acesso provisório do staff por chave, só fora de Production (FR-014, SC-003).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ChaveStaffTests(BackofficeFactory factory)
{
    private const string _cabecalho = "X-Chave-Staff";

    private static HttpRequestMessage Pedido(HttpMethod metodo, string caminho, string? chave, object? corpo = null)
    {
        var pedido = new HttpRequestMessage(metodo, caminho);
        if (chave is not null)
        {
            pedido.Headers.Add(_cabecalho, chave);
        }

        if (corpo is not null)
        {
            pedido.Content = JsonContent.Create(corpo);
        }

        return pedido;
    }

    [Fact]
    public async Task ChaveCerta_EmTestes_Atende()
    {
        using var pedido = Pedido(HttpMethod.Get, "/api/v1/exemplos/staff/quem-sou-eu", BackofficeFactory.ChaveStaffTeste);

        var resposta = await factory.CreateClient().SendAsync(pedido, TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("staff (chave provisória)");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("errada")]
    [InlineData("chave-staff-de-teste-0123456789abcdeX")]
    public async Task ChaveAusenteOuErrada_Responde401NaoAutorizadoEmProblemDetails(string? chave)
    {
        using var pedido = Pedido(HttpMethod.Get, "/api/v1/exemplos/staff/quem-sou-eu", chave);

        var resposta = await factory.CreateClient().SendAsync(pedido, TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        resposta.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        using var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        corpo.RootElement.GetProperty("code").GetString().Should().Be("NAO_AUTORIZADO");
    }

    [Fact]
    public async Task EmProducao_MesmoComAChaveCerta_Responde401()
    {
        await using var producao = factory.WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            b.UseSetting("Banco:AplicarMigracoesAoIniciar", "false");
        });
        using var pedido = Pedido(HttpMethod.Get, "/api/v1/exemplos/staff/quem-sou-eu", BackofficeFactory.ChaveStaffTeste);

        var resposta = await producao.CreateClient().SendAsync(pedido, TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CommandFeitoComAChave_AuditoriaRegistraOStaff()
    {
        var nome = $"staff-{Guid.NewGuid():N}";
        using var pedido = Pedido(HttpMethod.Post, "/api/v1/exemplos/staff/exemplos", BackofficeFactory.ChaveStaffTeste, new { nome });

        var resposta = await factory.CreateClient().SendAsync(pedido, TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = await resposta.Content.ReadFromJsonAsync<Guid>(TestContext.Current.CancellationToken);
        (await factory.ConsultarAsync<string>($"select \"UsuarioNome\" from comum.\"Auditoria\" where \"EntidadeId\" = '{id}'"))
            .Should().Be("staff (chave provisória)");
    }
}

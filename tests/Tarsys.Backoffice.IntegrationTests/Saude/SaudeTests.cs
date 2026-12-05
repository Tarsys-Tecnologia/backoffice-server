using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Saude;

/// <summary>US5: health checks (contracts/health.openapi.yaml, FR-022) e OpenAPI só fora de produção (FR-027).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class SaudeTests(BackofficeFactory factory)
{
    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

    [Fact]
    public async Task Health_ComBancoNoAr_Responde200Healthy()
    {
        var resposta = await factory.CreateClient().GetAsync("/health", TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        using var corpo = await JsonAsync(resposta);
        corpo.RootElement.GetProperty("status").GetString().Should().Be("Healthy");
    }

    [Fact]
    public async Task Ready_ComBancoNoAr_Responde200ComAVerificacaoDoBancoForaDeProducao()
    {
        var resposta = await factory.CreateClient().GetAsync("/health/ready", TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        using var corpo = await JsonAsync(resposta);
        corpo.RootElement.GetProperty("status").GetString().Should().Be("Healthy");
        corpo.RootElement.GetProperty("verificacoes").EnumerateArray()
            .Should().Contain(v => v.GetProperty("nome").GetString() == "banco");
    }

    [Fact]
    public async Task SemBanco_HealthContinua200_EReadyResponde503Unhealthy()
    {
        await using var semBanco = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Backoffice", "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2");
            b.UseSetting("Banco:AplicarMigracoesAoIniciar", "false");
        });
        var cliente = semBanco.CreateClient();

        var vivo = await cliente.GetAsync("/health", TestContext.Current.CancellationToken);
        var pronto = await cliente.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        vivo.StatusCode.Should().Be(HttpStatusCode.OK, "liveness não consulta o banco");
        pronto.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        using var corpo = await JsonAsync(pronto);
        corpo.RootElement.GetProperty("status").GetString().Should().Be("Unhealthy");
    }

    [Fact]
    public async Task OpenApi_ForaDeProducao_Disponivel()
    {
        var resposta = await factory.CreateClient().GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        using var corpo = await JsonAsync(resposta);
        corpo.RootElement.GetProperty("openapi").GetString().Should().StartWith("3.");
    }

    [Fact]
    public async Task EmProducao_OpenApiResponde404_EHealthSoTrazOStatus()
    {
        await using var producao = factory.WithWebHostBuilder(b =>
        {
            BackofficeFactory.ComoProducao(b);
        });
        var cliente = producao.CreateClient();

        (await cliente.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var pronto = await cliente.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        using var corpo = await JsonAsync(pronto);
        corpo.RootElement.TryGetProperty("verificacoes", out _).Should().BeFalse("detalhes por dependência só fora de produção");
    }

    [Fact]
    public async Task Scalar_ForaDeProducao_TelaDisponivelEChaveDoStaffNoDocumento()
    {
        var cliente = factory.CreateClient();

        var tela = await cliente.GetAsync("/scalar/v1", TestContext.Current.CancellationToken);
        tela.StatusCode.Should().Be(HttpStatusCode.OK);
        tela.Content.Headers.ContentType!.MediaType.Should().Be("text/html");

        using var documento = await JsonAsync(await cliente.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken));
        var chave = documento.RootElement.GetProperty("components").GetProperty("securitySchemes").GetProperty("ChaveStaff");
        chave.GetProperty("type").GetString().Should().Be("apiKey");
        chave.GetProperty("in").GetString().Should().Be("header");
        chave.GetProperty("name").GetString().Should().Be("X-Chave-Staff");
    }

    [Fact]
    public async Task EmProducao_ScalarResponde404()
    {
        await using var producao = factory.WithWebHostBuilder(BackofficeFactory.ComoProducao);

        (await producao.CreateClient().GetAsync("/scalar/v1", TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}

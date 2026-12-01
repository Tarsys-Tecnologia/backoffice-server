using System.Net;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Seguranca;

/// <summary>US6 (spec 002): CORS para o front de homologação, a partir de <c>Cors:Origens</c> (FR-022, research R10).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class CorsTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<HttpResponseMessage> PreRequisicaoAsync(string origem)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Options, "/api/v1/empresas");
        pedido.Headers.Add("Origin", origem);
        pedido.Headers.Add("Access-Control-Request-Method", "POST");
        pedido.Headers.Add("Access-Control-Request-Headers", "content-type,x-chave-staff");
        return await factory.CreateClient().SendAsync(pedido, Ct);
    }

    [Fact]
    public async Task PreRequisicao_OrigemPermitida_RecebeOsHeadersSemPrecisarDaChave()
    {
        var resposta = await PreRequisicaoAsync(BackofficeFactory.OrigemFrontTeste);

        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent);
        resposta.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(BackofficeFactory.OrigemFrontTeste);
        string.Join(",", resposta.Headers.GetValues("Access-Control-Allow-Headers")).ToLowerInvariant()
            .Should().Contain("x-chave-staff").And.Contain("content-type");
        string.Join(",", resposta.Headers.GetValues("Access-Control-Allow-Methods")).Should().Contain("POST");
    }

    [Fact]
    public async Task PreRequisicao_OutraOrigem_SemHeadersCors()
    {
        var resposta = await PreRequisicaoAsync("https://intruso.teste");

        resposta.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
    }

    [Fact]
    public async Task RequisicaoReal_OrigemPermitida_ExpoeLocationECorrelacao()
    {
        var cliente = EmpresasTests.ClienteStaff(factory);
        cliente.DefaultRequestHeaders.Add("Origin", BackofficeFactory.OrigemFrontTeste);

        var resposta = await cliente.GetAsync("/api/v1/produtos", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        resposta.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(BackofficeFactory.OrigemFrontTeste);
        string.Join(",", resposta.Headers.GetValues("Access-Control-Expose-Headers")).Should().Contain("Location").And.Contain("X-Correlation-Id");
    }
}

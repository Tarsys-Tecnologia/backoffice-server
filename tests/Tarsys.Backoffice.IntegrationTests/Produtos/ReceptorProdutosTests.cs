using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// T002 (spec 004, research R1, R13): os testes têm um destino por produto (CRM e TARSYSBOT), cada um com o seu host e
/// o seu segredo, e o receptor confere a assinatura como o CRM faz.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ReceptorProdutosTests(BackofficeFactory factory)
{
    [Theory]
    [InlineData("CRM", BackofficeFactory.HostCrm, BackofficeFactory.SegredoCrmTeste)]
    [InlineData("TARSYSBOT", BackofficeFactory.HostBot, BackofficeFactory.SegredoBotTeste)]
    public async Task EventoParaOProduto_ChegaNoHostDele_ComAssinaturaDoSegredoDele(string destino, string host, string segredo)
    {
        var ct = TestContext.Current.CancellationToken;
        var nome = $"para-{destino}-{Guid.NewGuid():N}";
        var resposta = await factory.CreateClient().PostAsJsonAsync("/api/v1/exemplos", new { nome, destinoEvento = destino }, ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);

        var recebido = await factory.Receptor.EsperarAsync(r => r.Corpo.Contains(nome, StringComparison.Ordinal), ct);

        recebido.Url.Host.Should().Be(host);
        recebido.AssinaturaValida(segredo).Should().BeTrue();
        recebido.AssinaturaValida(destino == "CRM" ? BackofficeFactory.SegredoBotTeste : BackofficeFactory.SegredoCrmTeste)
            .Should().BeFalse("cada produto tem o seu segredo");
    }
}

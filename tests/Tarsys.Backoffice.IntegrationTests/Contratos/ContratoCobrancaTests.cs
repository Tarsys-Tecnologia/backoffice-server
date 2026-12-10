using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// T031 (spec 008, FR-024): as rotas e métodos da cobrança (staff e Minha empresa) são exatamente os de
/// <c>specs/008-cobranca-e-gateway/contracts/cobranca-api.openapi.yaml</c>. O aviso do Mercado Pago tem contrato próprio
/// (<c>aviso-mercadopago.md</c>, formato do Mercado Pago) e é coberto pelos testes do aviso.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoCobrancaTests(BackofficeFactory factory)
{
    internal static bool DaApi008(string caminho) =>
        caminho.EndsWith("/preco", StringComparison.Ordinal)
        || caminho.EndsWith("/precos-extras", StringComparison.Ordinal)
        || caminho.EndsWith("/mensalidade", StringComparison.Ordinal)
        || caminho.EndsWith("/isencao", StringComparison.Ordinal)
        || caminho.Contains("/cobranca/", StringComparison.Ordinal)
        || caminho.StartsWith("/api/v1/faturas", StringComparison.Ordinal)
        || caminho.StartsWith("/api/v1/empresa/faturas", StringComparison.Ordinal);

    [Fact]
    public async Task OpenApiGerado_TemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DoContrato("008-cobranca-e-gateway", "cobranca-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, DaApi008);

        contrato.Should().HaveCount(15);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

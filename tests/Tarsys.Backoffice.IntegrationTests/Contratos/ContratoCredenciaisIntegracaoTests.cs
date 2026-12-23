using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>As rotas das credenciais de integração são exatamente as de <c>docs/contratos/credenciais-integracao-api.openapi.yaml</c> (spec 009).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoCredenciaisIntegracaoTests(BackofficeFactory factory)
{
    [Fact]
    public async Task OpenApiGerado_TemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DosDocs("credenciais-integracao-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, c => c.Contains("/credenciais-integracao", StringComparison.Ordinal));

        contrato.Should().HaveCount(4);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// As rotas e métodos do cadastro de produtos e módulos são exatamente os de <c>docs/contratos/produtos-api.openapi.yaml</c>.
/// O <c>GET .../{produto}/modulos</c> é do contrato da 007 e <c>.../{produto}/precos-extras</c> do da 008.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoCatalogoProdutosTests(BackofficeFactory factory)
{
    [Fact]
    public async Task OpenApiGerado_TemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DosDocs("produtos-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, c => c.StartsWith("/api/v1/produtos", StringComparison.Ordinal));
        geradas.RemoveWhere(o => o is "GET /api/v1/produtos/{produto}/modulos" or "GET /api/v1/produtos/{produto}/precos-extras"
            or "PUT /api/v1/produtos/{produto}/precos-extras"); // 007 e 008

        contrato.Should().HaveCount(6);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

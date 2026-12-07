using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// T037 (spec 004, FR-020): as rotas e métodos da configuração para os produtos e da API do staff da 004 são exatamente
/// os dos contratos <c>specs/004-contrato-com-produtos/contracts/configuracao-api.openapi.yaml</c> e
/// <c>staff-produtos-api.openapi.yaml</c>, como o T075 da 003. Os campos são cobertos pelos testes de cada história e
/// pelos schemas (T038).
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoProdutosTests(BackofficeFactory factory)
{
    private const string _spec = "004-contrato-com-produtos";

    private static bool DaApiDoStaff004(string caminho) =>
        caminho is "/api/v1/empresas/{id}/desativar" or "/api/v1/empresas/{id}/reativar"
        || (caminho.Contains("/produtos/", StringComparison.Ordinal) && !caminho.StartsWith("/api/v1/produtos/", StringComparison.Ordinal)) // /produtos/{produto}/modulos é da 007
        || caminho.StartsWith("/api/v1/outbox", StringComparison.Ordinal);

    [Fact]
    public async Task Configuracao_OpenApiGeradoTemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DoContrato(_spec, "configuracao-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, c => c.StartsWith("/api/v1/tenants", StringComparison.Ordinal));

        contrato.Should().HaveCount(1);
        geradas.Should().BeEquivalentTo(contrato);
    }

    [Fact]
    public async Task StaffProdutos_OpenApiGeradoTemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DoContrato(_spec, "staff-produtos-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, DaApiDoStaff004);

        contrato.Should().HaveCount(6);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

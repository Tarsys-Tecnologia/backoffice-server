using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// T029 (spec 007, FR-029): as rotas e métodos da API do staff da 007 (planos, módulos, exceções e parâmetros) são
/// exatamente os de <c>specs/007-planos-modulos-parametros/contracts/planos-parametros-api.openapi.yaml</c>. Os campos são
/// cobertos pelos testes de cada história e pelos schemas (T030).
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoPlanosTests(BackofficeFactory factory)
{
    private static bool DaApi007(string caminho) =>
        caminho.StartsWith("/api/v1/planos", StringComparison.Ordinal)
        || caminho.StartsWith("/api/v1/parametros", StringComparison.Ordinal)
        || caminho.StartsWith("/api/v1/produtos/", StringComparison.Ordinal)
        || (caminho.StartsWith("/api/v1/empresas/{id}/", StringComparison.Ordinal)
            && (caminho.Contains("/modulos", StringComparison.Ordinal) || caminho.EndsWith("/parametros", StringComparison.Ordinal)));

    [Fact]
    public async Task OpenApiGerado_TemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DoContrato("007-planos-modulos-parametros", "planos-parametros-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, DaApi007);

        contrato.Should().HaveCount(19);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

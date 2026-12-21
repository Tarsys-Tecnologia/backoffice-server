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
    /// <summary>Rotas da 008 sob os mesmos prefixos (preço e extras) ficam no contrato da 008.</summary>
    private static bool DaApi008(string caminho) =>
        caminho.EndsWith("/preco", StringComparison.Ordinal) || caminho.EndsWith("/precos-extras", StringComparison.Ordinal);

    private static bool DaApi007(string caminho) =>
        !DaApi008(caminho) && (caminho.StartsWith("/api/v1/planos", StringComparison.Ordinal)
        || caminho.StartsWith("/api/v1/parametros", StringComparison.Ordinal)
        || caminho is "/api/v1/produtos/{produto}/modulos"
        || (caminho.StartsWith("/api/v1/empresas/{id}/", StringComparison.Ordinal)
            && (caminho.Contains("/modulos", StringComparison.Ordinal) || caminho.EndsWith("/parametros", StringComparison.Ordinal))));

    [Fact]
    public async Task OpenApiGerado_TemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DoContrato("007-planos-modulos-parametros", "planos-parametros-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, DaApi007);
        geradas.Remove("POST /api/v1/produtos/{produto}/modulos"); // criar módulo: docs/contratos/produtos-api.openapi.yaml

        contrato.Should().HaveCount(19);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

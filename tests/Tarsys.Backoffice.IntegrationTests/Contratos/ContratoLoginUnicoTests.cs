using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// T075 (spec 003): as rotas e métodos da API de autenticação e da API de acessos do staff são exatamente os dos
/// contratos <c>specs/003-login-unico/contracts/autenticacao-api.openapi.yaml</c> e
/// <c>staff-acessos-api.openapi.yaml</c> (Art. VII). O OIDC (<c>/connect/*</c>) segue <c>oidc.md</c> e é coberto
/// pelos testes de fluxo. Os campos de cada resposta são cobertos pelos testes de cada história.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoLoginUnicoTests(BackofficeFactory factory)
{
    private const string _spec = "003-login-unico";

    [Fact]
    public async Task Autenticacao_OpenApiGeradoTemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DoContrato(_spec, "autenticacao-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, c => c.StartsWith("/api/v1/autenticacao", StringComparison.Ordinal));

        contrato.Should().HaveCount(10);
        geradas.Should().BeEquivalentTo(contrato);
    }

    [Fact]
    public async Task StaffAcessos_OpenApiGeradoTemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DoContrato(_spec, "staff-acessos-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, c => c.StartsWith("/api/v1/empresas/", StringComparison.Ordinal) && c.Contains("/acessos", StringComparison.Ordinal));

        contrato.Should().HaveCount(8);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

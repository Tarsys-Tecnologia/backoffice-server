using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>As rotas da consulta de auditoria são exatamente as de <c>docs/contratos/auditoria-api.openapi.yaml</c> (spec 009).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoAuditoriaTests(BackofficeFactory factory)
{
    [Fact]
    public async Task OpenApiGerado_TemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DosDocs("auditoria-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, c => c.StartsWith("/api/v1/auditoria", StringComparison.Ordinal));

        contrato.Should().HaveCount(2);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

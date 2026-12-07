using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>T029 (spec 006, FR-022, Art. VII): rotas e métodos do modo suporte iguais aos do contrato, nos dois sentidos.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoSuporteTests(BackofficeFactory factory)
{
    [Fact]
    public async Task Suporte_OpenApiGeradoTemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DoContrato("006-modo-suporte-staff", "suporte-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory, c => c.StartsWith("/api/v1/suporte", StringComparison.Ordinal));

        contrato.Should().HaveCount(4);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

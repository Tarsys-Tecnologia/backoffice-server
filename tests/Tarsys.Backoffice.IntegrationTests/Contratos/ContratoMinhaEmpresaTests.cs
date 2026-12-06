using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>T022 (spec 005, FR-019, Art. VII): rotas e métodos da área "Minha empresa" iguais aos do contrato, nos dois sentidos.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoMinhaEmpresaTests(BackofficeFactory factory)
{
    [Fact]
    public async Task MinhaEmpresa_OpenApiGeradoTemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesOpenApi.DoContrato("005-gestao-de-acessos-minha-empresa", "minha-empresa-api.openapi.yaml");
        var geradas = await OperacoesOpenApi.GeradasAsync(factory,
            c => c == "/api/v1/empresa" || c.StartsWith("/api/v1/acessos", StringComparison.Ordinal));

        contrato.Should().HaveCount(9);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

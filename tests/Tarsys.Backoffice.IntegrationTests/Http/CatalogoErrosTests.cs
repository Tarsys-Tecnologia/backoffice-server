using AwesomeAssertions;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.IntegrationTests.Http;

/// <summary>T004 (spec 003, FR-034): códigos novos do catálogo (docs/contratos/erros.md, visão §9.3) e o status de cada um.</summary>
public sealed class CatalogoErrosTests
{
    [Theory]
    [InlineData(Error.Codigos.CredenciaisInvalidas, "CREDENCIAIS_INVALIDAS", 401)]
    [InlineData(Error.Codigos.CodigoInvalido, "CODIGO_INVALIDO", 401)]
    [InlineData(Error.Codigos.MuitasTentativas, "MUITAS_TENTATIVAS", 429)]
    [InlineData(Error.Codigos.LinkInvalido, "LINK_INVALIDO", 410)]
    [InlineData(Error.Codigos.UsuarioDuplicado, "USUARIO_DUPLICADO", 409)]
    [InlineData(Error.Codigos.CargoNaoPermitido, "CARGO_NAO_PERMITIDO", 403)]
    public void CodigoNovo_TemOTextoEOStatusDoCatalogo(string constante, string codigo, int status)
    {
        constante.Should().Be(codigo);
        Problemas.StatusDe(codigo).Should().Be(status);
    }
}

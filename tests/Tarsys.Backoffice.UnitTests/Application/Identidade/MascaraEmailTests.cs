using AwesomeAssertions;
using Tarsys.Backoffice.Application.Identidade;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>E-mail mascarado mostrado na etapa do código (docs/front/02 e 03).</summary>
public sealed class MascaraEmailTests
{
    [Theory]
    [InlineData("joana@exemplo.com.br", "j•••@exemplo.com.br")]
    [InlineData("a@b.com", "a•••@b.com")]
    [InlineData(null, null)]
    [InlineData("sem-arroba", null)]
    public void Aplicar_MantemPrimeiraLetraEDominio(string? email, string? esperado) =>
        MascaraEmail.Aplicar(email).Should().Be(esperado);
}

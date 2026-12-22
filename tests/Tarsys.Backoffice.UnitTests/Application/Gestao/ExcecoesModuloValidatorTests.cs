using AwesomeAssertions;
using Tarsys.Backoffice.Application.Gestao.Features.Modulos;

namespace Tarsys.Backoffice.UnitTests.Application.Gestao;

/// <summary>O código de módulo tem 50 caracteres no banco; os validators das exceções aceitam até 50.</summary>
public sealed class ExcecoesModuloValidatorTests
{
    [Theory]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void DefinirExcecao_LimiteDoCodigoDoModulo(int tamanho, bool valido) =>
        new DefinirExcecaoModuloValidator()
            .Validate(new DefinirExcecaoModuloCommand(Guid.NewGuid(), new string('A', tamanho), true)).IsValid.Should().Be(valido);

    [Theory]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void RemoverExcecao_LimiteDoCodigoDoModulo(int tamanho, bool valido) =>
        new RemoverExcecaoModuloValidator()
            .Validate(new RemoverExcecaoModuloCommand(Guid.NewGuid(), new string('A', tamanho))).IsValid.Should().Be(valido);
}

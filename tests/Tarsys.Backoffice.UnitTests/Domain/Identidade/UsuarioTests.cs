using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;

namespace Tarsys.Backoffice.UnitTests.Domain.Identidade;

/// <summary>T005: nome de usuário (data-model.md <c>Acesso.Usuario</c>).</summary>
public sealed class UsuarioTests
{
    [Theory]
    [InlineData("carlos", "carlos")]
    [InlineData(" Carlos.Lima ", "carlos.lima")]
    [InlineData("ana_01-b", "ana_01-b")]
    [InlineData("abc", "abc")]
    public void Criar_Valido_NormalizaParaMinusculas(string entrada, string esperado) =>
        Usuario.Criar(entrada).Value.Valor.Should().Be(esperado);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("nome com espaco")]
    [InlineData("joão")]
    [InlineData("a@b")]
    [InlineData("abcdefghijklmnopqrstuvwxyz12345")]
    public void Criar_Invalido_Validacao(string? entrada)
    {
        var resultado = Usuario.Criar(entrada);

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
        resultado.Error.Campos.Should().ContainKey("usuario");
    }
}

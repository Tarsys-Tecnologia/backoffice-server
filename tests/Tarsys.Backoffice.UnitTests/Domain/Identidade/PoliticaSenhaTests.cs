using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;

namespace Tarsys.Backoffice.UnitTests.Domain.Identidade;

/// <summary>T006: política de senha (spec FR-005, research R6).</summary>
public sealed class PoliticaSenhaTests
{
    private static readonly HashSet<string> _comuns = ["123456", "senha123", "password"];

    private static Error? Validar(string senha, int minimo = 8) =>
        PoliticaSenha.Validar(senha, "carlos", minimo, s => _comuns.Contains(s.ToLowerInvariant()));

    [Theory]
    [InlineData("cavalo bateria")]
    [InlineData("semsimbolos9")]
    [InlineData("Lojadocarlos")]
    public void Validar_SenhaBoaSemSimbolos_Aceita(string senha) => Validar(senha).Should().BeNull();

    [Theory]
    [InlineData("curta1")]
    [InlineData("CARLOS")]
    [InlineData("Senha123")]
    [InlineData("PASSWORD")]
    [InlineData("")]
    public void Validar_SenhaRuim_ValidacaoNoCampoNovaSenha(string senha)
    {
        var erro = Validar(senha);

        erro!.Code.Should().Be(Error.Codigos.Validacao);
        erro.Campos.Should().ContainKey("novaSenha");
    }

    [Fact]
    public void Validar_UsaOMinimoDoParametro()
    {
        Validar("abcdefghij", minimo: 12).Should().NotBeNull();
        Validar("abcdefghijkl", minimo: 12).Should().BeNull();
    }

    [Fact]
    public void Validar_IgualAoUsuarioSemDiferenciarCaixaNemEspacos_Recusa() =>
        PoliticaSenha.Validar(" Carlos.Lima ", "carlos.lima", 8, _ => false).Should().NotBeNull();
}

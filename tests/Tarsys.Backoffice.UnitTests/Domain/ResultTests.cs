using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.UnitTests.Domain;

public sealed class ResultTests
{
    [Fact]
    public void Success_ComValor_EhSucessoComValorESemErro()
    {
        var resultado = Result<int>.Success(42);

        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Should().Be(42);
        resultado.Error.Should().BeNull();
    }

    [Fact]
    public void Failure_ComErro_EhFalhaComErroESemValor()
    {
        var erro = new Error("REGRA_NEGOCIO", "Algo não pode.");

        var resultado = Result<int>.Failure(erro);

        resultado.IsSuccess.Should().BeFalse();
        resultado.Error.Should().Be(erro);
    }

    [Fact]
    public void Value_EmResultadoDeFalha_LancaInvalidOperation()
    {
        var resultado = Result<int>.Failure(new Error("REGRA_NEGOCIO", "x"));

        var ler = () => resultado.Value;

        ler.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Validacao_ComErrosPorCampo_UsaCodigoVALIDACAOEGuardaOsCampos()
    {
        var erro = Error.Validacao(new Dictionary<string, string[]> { ["nome"] = ["Obrigatório."] });

        erro.Code.Should().Be(Error.Codigos.Validacao);
        erro.Campos.Should().ContainKey("nome");
    }

    [Fact]
    public void ConversaoImplicita_DeErro_ViraFalha()
    {
        Result<string> resultado = new Error("CONFLITO", "Estado incompatível.");

        resultado.IsSuccess.Should().BeFalse();
        resultado.Error!.Code.Should().Be("CONFLITO");
    }
}

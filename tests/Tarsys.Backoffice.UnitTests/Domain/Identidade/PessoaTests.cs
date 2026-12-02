using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;

namespace Tarsys.Backoffice.UnitTests.Domain.Identidade;

/// <summary>T007: Pessoa (data-model.md <c>Pessoa.*</c>).</summary>
public sealed class PessoaTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private static Pessoa Nova(string? email = "ana@exemplo.test", bool doisFatores = false) =>
        Pessoa.Criar(" Ana Lima ", email, doisFatores, _agora).Value;

    [Fact]
    public void Criar_GuardaNomeLimpoSemSenhaENaoConfirmado()
    {
        var pessoa = Nova();

        pessoa.Nome.Should().Be("Ana Lima");
        pessoa.Email.Should().Be("ana@exemplo.test");
        pessoa.EmailConfirmado.Should().BeFalse();
        pessoa.HashSenha.Should().BeNull();
        pessoa.TemSenha.Should().BeFalse();
        pessoa.CriadaEm.Should().Be(_agora);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Criar_NomeVazio_Validacao(string nome) =>
        Pessoa.Criar(nome, null, false, _agora).Error!.Campos.Should().ContainKey("nome");

    [Fact]
    public void Criar_DoisFatoresSemEmail_Validacao() =>
        Pessoa.Criar("Ana", null, doisFatores: true, _agora).Error!.Campos.Should().ContainKey("email");

    [Fact]
    public void ErrosSeguidos_BloqueiaNoLimiteEAcertoZera()
    {
        var pessoa = Nova();

        for (var i = 0; i < 4; i++)
        {
            pessoa.RegistrarErroDeSenha(_agora, tentativas: 5, minutos: 15).Should().BeFalse();
        }

        pessoa.ErrosSeguidos.Should().Be(4);
        pessoa.RegistrarAcerto();
        pessoa.ErrosSeguidos.Should().Be(0);

        for (var i = 0; i < 4; i++)
        {
            pessoa.RegistrarErroDeSenha(_agora, 5, 15);
        }

        pessoa.RegistrarErroDeSenha(_agora, 5, 15).Should().BeTrue("o quinto erro bloqueia");
        pessoa.BloqueadaAte.Should().Be(_agora.AddMinutes(15));
        pessoa.Bloqueada(_agora.AddMinutes(14)).Should().BeTrue();
        pessoa.Bloqueada(_agora.AddMinutes(15)).Should().BeFalse();
        pessoa.ErrosSeguidos.Should().Be(0);
    }

    [Fact]
    public void Desbloquear_LimpaBloqueioEErros()
    {
        var pessoa = Nova();
        for (var i = 0; i < 5; i++)
        {
            pessoa.RegistrarErroDeSenha(_agora, 5, 15);
        }

        pessoa.Desbloquear();

        pessoa.Bloqueada(_agora).Should().BeFalse();
        pessoa.ErrosSeguidos.Should().Be(0);
    }

    [Fact]
    public void SenhaProvisoria_ExigeTrocaEVence()
    {
        var pessoa = Nova(email: null);

        pessoa.DefinirSenhaProvisoria("hash-provisorio", _agora.AddHours(72));

        pessoa.TemSenha.Should().BeTrue();
        pessoa.PrecisaTrocarSenha.Should().BeTrue();
        pessoa.SenhaProvisoriaVencida(_agora.AddHours(71)).Should().BeFalse();
        pessoa.SenhaProvisoriaVencida(_agora.AddHours(72)).Should().BeTrue();

        pessoa.DefinirSenha("hash-definitivo");

        pessoa.PrecisaTrocarSenha.Should().BeFalse();
        pessoa.SenhaProvisoriaAte.Should().BeNull();
        pessoa.HashSenha.Should().Be("hash-definitivo");
    }

    [Theory]
    [InlineData(Cargo.StaffTarsys, false, true)]
    [InlineData(Cargo.Administrador, false, true)]
    [InlineData(Cargo.Gerente, false, true)]
    [InlineData(Cargo.Colaborador, false, false)]
    [InlineData(Cargo.Colaborador, true, true)]
    public void ExigeCodigo_SempreParaPrivilegiadoEOpcionalParaColaborador(Cargo cargo, bool doisFatores, bool exige) =>
        Nova(doisFatores: doisFatores).ExigeCodigo(cargo).Should().Be(exige);

    [Theory]
    [InlineData(Cargo.StaffTarsys)]
    [InlineData(Cargo.Administrador)]
    [InlineData(Cargo.Gerente)]
    public void ValidarEmailPara_CargoPrivilegiadoSemEmail_Validacao(Cargo cargo)
    {
        var erro = Nova(email: null).ValidarEmailPara(cargo);

        erro!.Code.Should().Be(Error.Codigos.Validacao);
        erro.Campos.Should().ContainKey("email");
    }

    [Fact]
    public void ValidarEmailPara_ColaboradorSemEmail_Aceita() =>
        Nova(email: null).ValidarEmailPara(Cargo.Colaborador).Should().BeNull();

    [Fact]
    public void ConfirmarEmail_MarcaConfirmado()
    {
        var pessoa = Nova();

        pessoa.ConfirmarEmail();

        pessoa.EmailConfirmado.Should().BeTrue();
    }
}

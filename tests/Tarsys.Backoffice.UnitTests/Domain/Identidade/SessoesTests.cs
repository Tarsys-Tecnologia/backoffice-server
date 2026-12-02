using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.UnitTests.Domain.Identidade;

/// <summary>Sessão de login, código do e-mail e token de uso único (data-model.md; adiantam T034, T039 e T055).</summary>
public sealed class SessoesTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Sessao_IniciaComEtapaESoComSenha()
    {
        var sessao = SessaoLogin.Iniciar(Guid.CreateVersion7(), EtapaLogin.CodigoEmail, "10.0.0.1", "Navegador", _agora);

        sessao.EtapaPendente.Should().Be(EtapaLogin.CodigoEmail);
        sessao.Amr.Should().Be("pwd");
        sessao.Concluida.Should().BeFalse();

        sessao.ConcluirCodigo(proxima: null);

        sessao.Amr.Should().Be("pwd otp");
        sessao.Concluida.Should().BeTrue();
    }

    [Fact]
    public void Sessao_CodigoSeguidoDeTrocaDeSenha()
    {
        var sessao = SessaoLogin.Iniciar(Guid.CreateVersion7(), EtapaLogin.CodigoEmail, null, null, _agora);

        sessao.ConcluirCodigo(EtapaLogin.TrocarSenha);
        sessao.EtapaPendente.Should().Be(EtapaLogin.TrocarSenha);
        sessao.ConcluirTrocaDeSenha();

        sessao.Concluida.Should().BeTrue();
        sessao.Amr.Should().Be("pwd otp");
    }

    [Fact]
    public void Sessao_ExpiraPorOciosoEPorMaximo()
    {
        var sessao = SessaoLogin.Iniciar(Guid.CreateVersion7(), null, null, null, _agora);
        var ocioso = TimeSpan.FromMinutes(30);
        var maximo = TimeSpan.FromHours(12);

        sessao.Ativa(_agora.AddMinutes(30), ocioso, maximo).Should().BeTrue();
        sessao.Ativa(_agora.AddMinutes(31), ocioso, maximo).Should().BeFalse("passou do ocioso");

        for (var t = _agora.AddMinutes(25); t <= _agora.AddHours(12); t = t.AddMinutes(25))
        {
            sessao.RegistrarAtividade(t);
        }

        sessao.Ativa(_agora.AddHours(12), ocioso, maximo).Should().BeTrue();
        sessao.Ativa(_agora.AddHours(12).AddMinutes(1), ocioso, maximo).Should().BeFalse("passou do máximo");
    }

    [Fact]
    public void Sessao_Encerrada_NaoEstaAtiva()
    {
        var sessao = SessaoLogin.Iniciar(Guid.CreateVersion7(), null, null, null, _agora);

        sessao.Encerrar(_agora);

        sessao.Ativa(_agora, TimeSpan.FromHours(1), TimeSpan.FromHours(1)).Should().BeFalse();
        sessao.EncerradaEm.Should().Be(_agora);
    }

    [Fact]
    public void Sessao_NavegadorTruncadoEm300()
    {
        var sessao = SessaoLogin.Iniciar(Guid.CreateVersion7(), null, "1.2.3.4", new string('x', 500), _agora);

        sessao.Navegador!.Length.Should().Be(300);
    }

    [Fact]
    public void Codigo_CertoUmaVez_HashNuncaIgualAoCodigo()
    {
        var codigo = CodigoVerificacao.Criar(Guid.CreateVersion7(), "123456", _agora, TimeSpan.FromMinutes(10));

        codigo.HashCodigo.Should().NotContain("123456");
        codigo.Conferir("123456", _agora.AddMinutes(9)).IsSuccess.Should().BeTrue();
        codigo.UsadoEm.Should().Be(_agora.AddMinutes(9));
        codigo.Conferir("123456", _agora.AddMinutes(9)).Error!.Code.Should().Be(Error.Codigos.CodigoInvalido);
    }

    [Fact]
    public void Codigo_Vencido_Invalido() =>
        CodigoVerificacao.Criar(Guid.CreateVersion7(), "123456", _agora, TimeSpan.FromMinutes(10))
            .Conferir("123456", _agora.AddMinutes(10)).Error!.Code.Should().Be(Error.Codigos.CodigoInvalido);

    [Fact]
    public void Codigo_CincoErros_EsgotaMesmoComOCerto()
    {
        var codigo = CodigoVerificacao.Criar(Guid.CreateVersion7(), "123456", _agora, TimeSpan.FromMinutes(10));

        for (var i = 0; i < 5; i++)
        {
            codigo.Conferir("000000", _agora).Error!.Code.Should().Be(Error.Codigos.CodigoInvalido);
        }

        codigo.Esgotado.Should().BeTrue();
        codigo.Conferir("123456", _agora).Error!.Code.Should().Be(Error.Codigos.CodigoInvalido);
    }

    [Fact]
    public void Codigo_ReenvioSoDepoisDe60Segundos()
    {
        var codigo = CodigoVerificacao.Criar(Guid.CreateVersion7(), "123456", _agora, TimeSpan.FromMinutes(10));

        codigo.EsperaParaReenvio(_agora.AddSeconds(20)).Should().Be(TimeSpan.FromSeconds(40));
        codigo.EsperaParaReenvio(_agora.AddSeconds(60)).Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Codigo_MesmoCodigoEmRegistrosDiferentes_HashesDiferentes()
    {
        var a = CodigoVerificacao.Criar(Guid.CreateVersion7(), "123456", _agora, TimeSpan.FromMinutes(10));
        var b = CodigoVerificacao.Criar(Guid.CreateVersion7(), "123456", _agora, TimeSpan.FromMinutes(10));

        a.HashCodigo.Should().NotBe(b.HashCodigo);
    }

    [Fact]
    public void TokenUsoUnico_UsaUmaVezEVence()
    {
        var token = TokenUsoUnico.Criar(Guid.CreateVersion7(), FinalidadeToken.Convite, "segredo-do-link", _agora, TimeSpan.FromHours(72));

        token.HashToken.Should().Be(TokenUsoUnico.Hash("segredo-do-link")).And.NotContain("segredo");
        token.Usar(_agora.AddHours(1)).IsSuccess.Should().BeTrue();
        token.Usar(_agora.AddHours(1)).Error!.Code.Should().Be(Error.Codigos.LinkInvalido);

        TokenUsoUnico.Criar(Guid.CreateVersion7(), FinalidadeToken.RedefinicaoSenha, "x", _agora, TimeSpan.FromHours(1))
            .Usar(_agora.AddHours(1)).Error!.Code.Should().Be(Error.Codigos.LinkInvalido);
    }

    [Fact]
    public void TokenUsoUnico_Invalidado_NaoUsa()
    {
        var token = TokenUsoUnico.Criar(Guid.CreateVersion7(), FinalidadeToken.Convite, "t", _agora, TimeSpan.FromHours(72));

        token.Invalidar(_agora);

        token.Usar(_agora).Error!.Code.Should().Be(Error.Codigos.LinkInvalido);
    }

    [Fact]
    public void Registro_TruncaNavegadorENaoTemCampoDeSegredo()
    {
        var registro = RegistroAutenticacao.Registrar(EventoAutenticacao.LoginFalha, "SenhaErrada", null, null,
            "1.2.3.4", new string('n', 400), "corr", _agora);

        registro.Navegador!.Length.Should().Be(300);
        typeof(RegistroAutenticacao).GetProperties().Select(p => p.Name)
            .Should().NotContain(n => n.Contains("Senha", StringComparison.Ordinal) || n.Contains("Codigo", StringComparison.Ordinal) || n.Contains("Token", StringComparison.Ordinal));
    }
}

using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>T022 (spec 003, FR-006, FR-007): entrar com código da empresa + usuário + senha.</summary>
public sealed class EntrarHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly EmpresaConsulta _empresa = new(Guid.CreateVersion7(), "EXEMPLO", "Exemplo", Ativa: true);

    private readonly IGestaoConsulta _gestao = Substitute.For<IGestaoConsulta>();
    private readonly IAcessoRepositorio _acessos = Substitute.For<IAcessoRepositorio>();
    private readonly ISessaoRepositorio _sessoes = Substitute.For<ISessaoRepositorio>();
    private readonly IHashSenha _hash = Substitute.For<IHashSenha>();
    private readonly ICorrelacao _correlacao = Substitute.For<ICorrelacao>();
    private readonly IOrigemRequest _origem = Substitute.For<IOrigemRequest>();
    private readonly IGeradorSegredo _gerador = Substitute.For<IGeradorSegredo>();
    private readonly IEnvioEmail _email = Substitute.For<IEnvioEmail>();
    private readonly IFilaEmail _fila = Substitute.For<IFilaEmail>();
    private readonly IParametros _parametros = Substitute.For<IParametros>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    public EntrarHandlerTests()
    {
        _gestao.ObterEmpresaPorCodigoAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((EmpresaConsulta?)null);
        _gestao.ObterEmpresaPorCodigoAsync(Arg.Is<string>(c => string.Equals(c.Trim(), "EXEMPLO", StringComparison.OrdinalIgnoreCase)), Arg.Any<CancellationToken>()).Returns(_empresa);
        _hash.Conferir(Arg.Any<string>(), Arg.Any<string>()).Returns((false, (string?)null));
        _hash.Conferir("hash-certo", "senha-certa").Returns((true, (string?)null));
        _correlacao.Id.Returns("corr-1");
        _origem.Ip.Returns("10.0.0.1");
        _origem.Navegador.Returns("Navegador de teste");
        _gerador.Codigo().Returns("048392");
        _email.EnviarAsync(Arg.Any<MensagemEmail>(), Arg.Any<CancellationToken>()).Returns(Result<Unit>.Success(Unit.Value));
        _parametros.ObterAsync<int>("auth.codigoEmail.validadeMinutos", Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(10);
        _parametros.ObterAsync<int>("auth.bloqueio.tentativas", Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(5);
        _parametros.ObterAsync<int>("auth.bloqueio.minutos", Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(15);
    }

    private EntrarHandler Handler => new(_gestao, _acessos, _sessoes, _hash, _gerador, _email, _fila, _parametros, _correlacao, _origem, _relogio);

    private (Acesso Acesso, Pessoa Pessoa) Cadastrar(Cargo cargo = Cargo.Colaborador, bool ativo = true, string? email = null,
        bool doisFatores = false, DateTimeOffset? provisoriaAte = null)
    {
        var pessoa = Pessoa.Criar("Joana", email ?? (cargo.Privilegiado() || doisFatores ? "joana@exemplo.test" : null), doisFatores, _agora).Value;
        if (provisoriaAte is { } ate)
        {
            pessoa.DefinirSenhaProvisoria("hash-certo", ate);
        }
        else
        {
            pessoa.DefinirSenha("hash-certo");
        }

        var acesso = Acesso.Criar(pessoa, _empresa.Id, Usuario.Criar("joana").Value, cargo, [Guid.CreateVersion7()],
            cargo == Cargo.StaffTarsys ? ["BACKOFFICE"] : ["CRM"], ["CRM", "TARSYSBOT"], _agora).Value;
        if (ativo)
        {
            acesso.Ativar(_agora);
        }

        _acessos.ObterPorUsuarioAsync(_empresa.Id, "joana", Arg.Any<CancellationToken>()).Returns((acesso, pessoa));
        return (acesso, pessoa);
    }

    private static EntrarCommand Comando(string codigo = "exemplo", string usuario = "joana", string senha = "senha-certa") =>
        new(codigo, usuario, senha);

    [Theory]
    [InlineData("exemplo")]
    [InlineData(" EXEMPLO ")]
    [InlineData("Exemplo")]
    public async Task Colaborador_SemDoisFatores_ConcluidoComSessaoESucessoRegistrado(string codigo)
    {
        var (acesso, _) = Cadastrar();

        var resultado = await Handler.Handle(Comando(codigo), CancellationToken.None);

        resultado.Value.Recusado.Should().BeFalse();
        resultado.Value.Etapa.Should().BeNull();
        _sessoes.Received(1).Adicionar(Arg.Is<SessaoLogin>(s =>
            s.Id == resultado.Value.SessaoId && s.AcessoId == acesso.Id && s.Concluida && s.Amr == "pwd" && s.Ip == "10.0.0.1"));
        _sessoes.Received(1).Registrar(Arg.Is<RegistroAutenticacao>(r =>
            r.Evento == EventoAutenticacao.LoginSucesso && r.AcessoId == acesso.Id && r.EmpresaId == _empresa.Id && r.CorrelationId == "corr-1"));
    }

    [Fact]
    public async Task UsuarioEmMaiusculas_AchaOAcesso()
    {
        Cadastrar();

        (await Handler.Handle(Comando(usuario: "JOANA"), CancellationToken.None)).Value.Recusado.Should().BeFalse();
    }

    [Theory]
    [InlineData("naoexiste", "joana", "senha-certa", "EmpresaInexistente")]
    [InlineData("exemplo", "outro", "senha-certa", "UsuarioInexistente")]
    [InlineData("exemplo", "joana", "senha-errada", "SenhaErrada")]
    public async Task Recusa_SempreRecusadoComMotivoInternoEHashCalculado(string codigo, string usuario, string senha, string motivo)
    {
        Cadastrar();

        var resultado = await Handler.Handle(Comando(codigo, usuario, senha), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue("a recusa precisa gravar o registro de autenticação (a transação confirma)");
        resultado.Value.Recusado.Should().BeTrue();
        resultado.Value.SessaoId.Should().BeNull();
        _hash.Received(1).Conferir(Arg.Any<string>(), senha);
        _sessoes.DidNotReceive().Adicionar(Arg.Any<SessaoLogin>());
        _sessoes.Received(1).Registrar(Arg.Is<RegistroAutenticacao>(r => r.Evento == EventoAutenticacao.LoginFalha && r.Motivo == motivo));
    }

    [Fact]
    public async Task AcessoDesativado_Recusado()
    {
        var (acesso, _) = Cadastrar();
        acesso.Desativar(_agora);

        var resultado = await Handler.Handle(Comando(), CancellationToken.None);

        resultado.Value.Recusado.Should().BeTrue();
        _sessoes.Received(1).Registrar(Arg.Is<RegistroAutenticacao>(r => r.Motivo == "AcessoDesativado"));
    }

    [Fact]
    public async Task AcessoPendenteSemSenhaProvisoria_Recusado()
    {
        Cadastrar(ativo: false);

        (await Handler.Handle(Comando(), CancellationToken.None)).Value.Recusado.Should().BeTrue();
    }

    [Fact]
    public async Task EmpresaDesativada_Recusado()
    {
        Cadastrar();
        _gestao.ObterEmpresaPorCodigoAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_empresa with { Ativa = false });

        var resultado = await Handler.Handle(Comando(), CancellationToken.None);

        resultado.Value.Recusado.Should().BeTrue();
        _hash.Received(1).Conferir(Arg.Any<string>(), "senha-certa");
    }

    [Fact]
    public async Task PendenteComSenhaProvisoriaValida_EtapaTrocarSenha()
    {
        Cadastrar(ativo: false, provisoriaAte: _agora.AddHours(1));

        var resultado = await Handler.Handle(Comando(), CancellationToken.None);

        resultado.Value.Recusado.Should().BeFalse();
        resultado.Value.Etapa.Should().Be("TrocarSenha");
    }

    [Fact]
    public async Task SenhaProvisoriaVencida_Recusado() =>
        (await PrepararEEntrar(() => Cadastrar(ativo: false, provisoriaAte: _agora))).Value.Recusado.Should().BeTrue();

    [Theory]
    [InlineData(Cargo.Administrador, false)]
    [InlineData(Cargo.Colaborador, true)]
    public async Task CargoPrivilegiadoOuColaboradorCom2FA_EtapaCodigoEmail(Cargo cargo, bool doisFatores)
    {
        Cadastrar(cargo, doisFatores: doisFatores);

        (await Handler.Handle(Comando(), CancellationToken.None)).Value.Etapa.Should().Be("CodigoEmail");
    }

    [Fact]
    public async Task EtapaCodigoEmail_CriaOCodigoEMandaOEmailNaHora()
    {
        Cadastrar(Cargo.Administrador);

        var resultado = await Handler.Handle(Comando(), CancellationToken.None);

        resultado.Value.EmailMascarado.Should().Be("j•••@exemplo.test");
        _sessoes.Received(1).Adicionar(Arg.Is<CodigoVerificacao>(c =>
            c.SessaoLoginId == resultado.Value.SessaoId && c.ExpiraEm == _agora.AddMinutes(10) && c.Conferir("048392", _agora).IsSuccess));
        await _email.Received(1).EnviarAsync(Arg.Is<MensagemEmail>(m =>
            m.Para.Single().Email == "joana@exemplo.test" && m.Texto.Contains("048392", StringComparison.Ordinal)
            && !m.Assunto.Contains("048392", StringComparison.Ordinal)), Arg.Any<CancellationToken>());
        _sessoes.Received(1).Registrar(Arg.Is<RegistroAutenticacao>(r => r.Evento == EventoAutenticacao.CodigoEnviado));
    }

    [Fact]
    public async Task EtapaCodigoEmail_EnvioFalhou_DevolveOErroDoEnvio()
    {
        Cadastrar(Cargo.Administrador);
        _email.EnviarAsync(Arg.Any<MensagemEmail>(), Arg.Any<CancellationToken>())
            .Returns(Result<Unit>.Failure(new Error("ENVIO_EMAIL_FALHOU", "Falhou.")));

        (await Handler.Handle(Comando(), CancellationToken.None)).Error!.Code.Should().Be("ENVIO_EMAIL_FALHOU");
    }

    [Fact]
    public async Task HashComFormatoAntigo_GravaONovoHash()
    {
        var (_, pessoa) = Cadastrar();
        _hash.Conferir("hash-certo", "senha-certa").Returns((true, "hash-novo"));

        await Handler.Handle(Comando(), CancellationToken.None);

        pessoa.HashSenha.Should().Be("hash-novo");
    }

    [Fact]
    public async Task QuintoErroSeguido_BloqueiaRegistraEAvisaPorEmail()
    {
        var (_, pessoa) = Cadastrar(email: "joana@exemplo.test");

        for (var i = 0; i < 5; i++)
        {
            (await Handler.Handle(Comando(senha: "errada"), CancellationToken.None)).Value.Recusado.Should().BeTrue();
        }

        pessoa.Bloqueada(_agora).Should().BeTrue();
        pessoa.BloqueadaAte.Should().Be(_agora.AddMinutes(15));
        _sessoes.Received(1).Registrar(Arg.Is<RegistroAutenticacao>(r => r.Evento == EventoAutenticacao.Bloqueio));
        _fila.Received(1).Enfileirar(Arg.Is<MensagemEmail>(m => m.Assunto == ModelosEmail.AssuntoBloqueio));
    }

    [Fact]
    public async Task Bloqueada_SenhaCertaRecusadaComMotivoBloqueada_SemContarErro()
    {
        var (_, pessoa) = Cadastrar();
        for (var i = 0; i < 5; i++)
        {
            await Handler.Handle(Comando(senha: "errada"), CancellationToken.None);
        }

        var resultado = await Handler.Handle(Comando(), CancellationToken.None);

        resultado.Value.Recusado.Should().BeTrue();
        _sessoes.Received(1).Registrar(Arg.Is<RegistroAutenticacao>(r => r.Motivo == "Bloqueada"));
        _hash.Received().Conferir("hash-certo", "senha-certa"); // o hash é conferido assim mesmo (tempo igual, SC-003)
        _sessoes.DidNotReceive().Adicionar(Arg.Any<SessaoLogin>());
        pessoa.ErrosSeguidos.Should().Be(0);

        _relogio.Advance(TimeSpan.FromMinutes(15));
        (await Handler.Handle(Comando(), CancellationToken.None)).Value.Recusado.Should().BeFalse("o bloqueio acabou");
    }

    [Fact]
    public async Task Acerto_ZeraOsErrosSeguidos()
    {
        var (_, pessoa) = Cadastrar();
        for (var i = 0; i < 4; i++)
        {
            await Handler.Handle(Comando(senha: "errada"), CancellationToken.None);
        }

        await Handler.Handle(Comando(), CancellationToken.None);

        pessoa.ErrosSeguidos.Should().Be(0);
        _fila.DidNotReceive().Enfileirar(Arg.Any<MensagemEmail>());
    }

    [Fact]
    public void Validator_FormatosDoContrato()
    {
        var erros = new EntrarValidator().Validate(new EntrarCommand("a b", "x", "")).Errors.Select(e => e.PropertyName);

        erros.Should().Contain(["CodigoEmpresa", "Usuario", "Senha"]);
        new EntrarValidator().Validate(new EntrarCommand("exemplo", "Joana.Lima", "s")).IsValid.Should().BeTrue();
    }

    private async Task<Tarsys.Backoffice.Domain.Abstractions.Result<ResultadoEntrar>> PrepararEEntrar(Action preparar)
    {
        preparar();
        return await Handler.Handle(Comando(), CancellationToken.None);
    }
}

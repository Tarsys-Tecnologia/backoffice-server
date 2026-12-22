using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>T036 (spec 003, FR-008): confirmar e reenviar o código do e-mail.</summary>
public sealed class CodigoHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly ISessaoRepositorio _sessoes = Substitute.For<ISessaoRepositorio>();
    private readonly IAcessoRepositorio _acessos = Substitute.For<IAcessoRepositorio>();
    private readonly IGeradorSegredo _gerador = Substitute.For<IGeradorSegredo>();
    private readonly IEnvioEmail _email = Substitute.For<IEnvioEmail>();
    private readonly IParametros _parametros = Substitute.For<IParametros>();
    private readonly ICorrelacao _correlacao = Substitute.For<ICorrelacao>();
    private readonly IOrigemRequest _origem = Substitute.For<IOrigemRequest>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    public CodigoHandlerTests()
    {
        _gerador.Codigo().Returns("111222");
        _email.EnviarAsync(Arg.Any<MensagemEmail>(), Arg.Any<CancellationToken>()).Returns(Result<Unit>.Success(Unit.Value));
        _parametros.ObterAsync<int>("auth.codigoEmail.validadeMinutos", Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(10);
    }

    private (SessaoLogin Sessao, CodigoVerificacao Codigo, Pessoa Pessoa) Preparar(EtapaLogin? etapa = EtapaLogin.CodigoEmail, bool provisoria = false)
    {
        var pessoa = Pessoa.Criar("Ana", "ana@exemplo.test", false, _agora).Value;
        if (provisoria)
        {
            pessoa.DefinirSenhaProvisoria("hash", _agora.AddHours(1));
        }
        else
        {
            pessoa.DefinirSenha("hash");
        }

        var acesso = Acesso.Criar(pessoa, Guid.CreateVersion7(), Usuario.Criar("ana").Value, Cargo.Administrador, [], ["CRM"], ["CRM", "TARSYSBOT"], _agora).Value;
        acesso.Ativar(_agora);
        var sessao = SessaoLogin.Iniciar(acesso.Id, etapa, null, null, _agora);
        var codigo = CodigoVerificacao.Criar(sessao.Id, "048392", _agora, TimeSpan.FromMinutes(10));
        _sessoes.ObterSessaoAsync(sessao.Id, Arg.Any<CancellationToken>()).Returns(sessao);
        _sessoes.ObterCodigoVivoAsync(sessao.Id, Arg.Any<CancellationToken>()).Returns(codigo);
        _acessos.ObterAsync(acesso.Id, Arg.Any<CancellationToken>()).Returns((acesso, pessoa));
        return (sessao, codigo, pessoa);
    }

    private ConfirmarCodigoHandler Confirmar => new(_sessoes, _acessos, _correlacao, _origem, _relogio);

    private ReenviarCodigoHandler Reenviar => new(_sessoes, _acessos, _gerador, _email, _parametros, _correlacao, _origem, _relogio);

    [Fact]
    public async Task Confirmar_CodigoCerto_ConcluiComOtp()
    {
        var (sessao, _, _) = Preparar();

        var resultado = await Confirmar.Handle(new ConfirmarCodigoCommand(sessao.Id, "048392"), CancellationToken.None);

        resultado.Value.Recusado.Should().BeFalse();
        resultado.Value.Etapa.Should().BeNull();
        sessao.Concluida.Should().BeTrue();
        sessao.Amr.Should().Be("pwd otp");
    }

    [Fact]
    public async Task Confirmar_ComSenhaProvisoria_SegueParaTrocarSenha()
    {
        var (sessao, _, _) = Preparar(provisoria: true);

        (await Confirmar.Handle(new ConfirmarCodigoCommand(sessao.Id, "048392"), CancellationToken.None)).Value.Etapa.Should().Be("TrocarSenha");
        sessao.EtapaPendente.Should().Be(EtapaLogin.TrocarSenha);
    }

    [Fact]
    public async Task Confirmar_Errado_RecusadoEContaATentativaQuintoErroEncerraASessao()
    {
        var (sessao, codigo, _) = Preparar();

        for (var i = 1; i <= 5; i++)
        {
            var resultado = await Confirmar.Handle(new ConfirmarCodigoCommand(sessao.Id, "000000"), CancellationToken.None);
            resultado.IsSuccess.Should().BeTrue("a tentativa precisa ser gravada (a transação confirma)");
            resultado.Value.Recusado.Should().BeTrue();
        }

        codigo.Esgotado.Should().BeTrue();
        sessao.EncerradaEm.Should().Be(_agora);
        _sessoes.Received(5).Registrar(Arg.Is<RegistroAutenticacao>(r => r.Evento == EventoAutenticacao.CodigoFalha));
    }

    [Fact]
    public async Task Confirmar_SessaoSemEtapaDeCodigo_NaoAutorizado()
    {
        var (sessao, _, _) = Preparar(etapa: null);

        (await Confirmar.Handle(new ConfirmarCodigoCommand(sessao.Id, "048392"), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);
    }

    [Fact]
    public async Task Reenviar_AntesDe60s_DevolveAEspera()
    {
        var (sessao, _, _) = Preparar();
        _relogio.Advance(TimeSpan.FromSeconds(20));

        var resultado = await Reenviar.Handle(new ReenviarCodigoCommand(sessao.Id), CancellationToken.None);

        resultado.Value.EsperaSegundos.Should().Be(40);
        await _email.DidNotReceive().EnviarAsync(Arg.Any<MensagemEmail>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reenviar_Depois_CriaCodigoNovoEManda()
    {
        var (sessao, antigo, _) = Preparar();
        _relogio.Advance(TimeSpan.FromSeconds(61));

        var resultado = await Reenviar.Handle(new ReenviarCodigoCommand(sessao.Id), CancellationToken.None);

        resultado.Value.EsperaSegundos.Should().Be(0);
        antigo.Conferir("048392", _relogio.GetUtcNow()).IsSuccess.Should().BeFalse("o anterior deixa de valer");
        _sessoes.Received(1).Adicionar(Arg.Is<CodigoVerificacao>(c => c.SessaoLoginId == sessao.Id));
        await _email.Received(1).EnviarAsync(Arg.Is<MensagemEmail>(m => m.Texto.Contains("111222", StringComparison.Ordinal)), Arg.Any<CancellationToken>());
    }
}

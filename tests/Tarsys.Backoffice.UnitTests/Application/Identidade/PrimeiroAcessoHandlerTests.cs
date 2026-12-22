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

/// <summary>US3 (spec 003, FR-009, FR-012, FR-013): convite, ativação e troca de senha.</summary>
public sealed class PrimeiroAcessoHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly EmpresaConsulta _empresa = new(Guid.CreateVersion7(), "EXEMPLO", "Exemplo Ltda", true);

    private readonly IAcessoRepositorio _acessos = Substitute.For<IAcessoRepositorio>();
    private readonly ISessaoRepositorio _sessoes = Substitute.For<ISessaoRepositorio>();
    private readonly IGestaoConsulta _gestao = Substitute.For<IGestaoConsulta>();
    private readonly IGeradorSegredo _gerador = Substitute.For<IGeradorSegredo>();
    private readonly IFilaEmail _fila = Substitute.For<IFilaEmail>();
    private readonly IEnderecosLogin _enderecos = Substitute.For<IEnderecosLogin>();
    private readonly IParametros _parametros = Substitute.For<IParametros>();
    private readonly IHashSenha _hash = Substitute.For<IHashSenha>();
    private readonly ISenhasComuns _comuns = Substitute.For<ISenhasComuns>();
    private readonly IRevogacaoSessoes _revogacao = Substitute.For<IRevogacaoSessoes>();
    private readonly ICorrelacao _correlacao = Substitute.For<ICorrelacao>();
    private readonly IOrigemRequest _origem = Substitute.For<IOrigemRequest>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    public PrimeiroAcessoHandlerTests()
    {
        _gerador.TokenLink().Returns("token-do-link");
        _enderecos.Ativar("token-do-link").Returns("https://login.teste/ativar?token=token-do-link");
        _parametros.ObterAsync<int>("auth.convite.validadeHoras", Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(72);
        _parametros.ObterAsync<int>("auth.senha.tamanhoMinimo", Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(8);
        _hash.Gerar(Arg.Any<string>()).Returns(c => $"hash:{c.Arg<string>()}");
        _hash.Conferir(Arg.Any<string>(), Arg.Any<string>()).Returns(c => (c.ArgAt<string>(0) == $"hash:{c.ArgAt<string>(1)}", (string?)null));
        _comuns.Contem("123456789").Returns(true);
        _gestao.ObterEmpresaAsync(_empresa.Id, Arg.Any<CancellationToken>()).Returns(_empresa);
    }

    private (Acesso Acesso, Pessoa Pessoa) Pendente(string? email = "carlos@exemplo.test")
    {
        var pessoa = Pessoa.Criar("Carlos", email, false, _agora).Value;
        var acesso = Acesso.Criar(pessoa, _empresa.Id, Usuario.Criar("carlos").Value, Cargo.Colaborador, [Guid.CreateVersion7()], ["CRM"], ["CRM", "TARSYSBOT"], _agora).Value;
        _acessos.ObterAsync(acesso.Id, Arg.Any<CancellationToken>()).Returns((acesso, pessoa));
        return (acesso, pessoa);
    }

    private TokenUsoUnico ConviteValido(Acesso acesso)
    {
        var token = TokenUsoUnico.Criar(acesso.Id, FinalidadeToken.Convite, "token-do-link", _agora, TimeSpan.FromHours(72));
        _sessoes.ObterTokenAsync(TokenUsoUnico.Hash("token-do-link"), Arg.Any<CancellationToken>()).Returns(token);
        return token;
    }

    [Fact]
    public async Task EnviarConvite_InvalidaOsAnterioresGuardaOHashEEnfileiraOEmailComOLink()
    {
        var (acesso, _) = Pendente();
        var anterior = TokenUsoUnico.Criar(acesso.Id, FinalidadeToken.Convite, "antigo", _agora, TimeSpan.FromHours(72));
        _sessoes.TokensValidosAsync(acesso.Id, FinalidadeToken.Convite, _agora, Arg.Any<CancellationToken>()).Returns([anterior]);

        var resultado = await new EnviarConviteHandler(_acessos, _sessoes, _gestao, _gerador, _fila, _enderecos, _parametros, _relogio)
            .Handle(new EnviarConviteCommand(acesso.Id), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        anterior.InvalidadoEm.Should().Be(_agora);
        _sessoes.Received(1).Adicionar(Arg.Is<TokenUsoUnico>(t =>
            t.AcessoId == acesso.Id && t.Finalidade == FinalidadeToken.Convite && t.HashToken == TokenUsoUnico.Hash("token-do-link")
            && t.ExpiraEm == _agora.AddHours(72)));
        _fila.Received(1).Enfileirar(Arg.Is<MensagemEmail>(m =>
            m.Para.Single().Email == "carlos@exemplo.test" && m.Texto.Contains("https://login.teste/ativar?token=token-do-link", StringComparison.Ordinal)
            && m.Texto.Contains("EXEMPLO", StringComparison.Ordinal) && m.Texto.Contains("carlos", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task EnviarConvite_AcessoSemEmailOuAtivo_RegraNegocio()
    {
        var (semEmail, _) = Pendente(email: null);
        var handler = new EnviarConviteHandler(_acessos, _sessoes, _gestao, _gerador, _fila, _enderecos, _parametros, _relogio);
        (await handler.Handle(new EnviarConviteCommand(semEmail.Id), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);

        var (ativo, _) = Pendente();
        ativo.Ativar(_agora);
        (await handler.Handle(new EnviarConviteCommand(ativo.Id), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Conflito);
    }

    [Fact]
    public async Task ConsultarConvite_Valido_DadosParaATela()
    {
        var (acesso, _) = Pendente();
        ConviteValido(acesso);

        var dados = (await new ConsultarConviteHandler(_sessoes, _acessos, _gestao, _parametros, _relogio)
            .Handle(new ConsultarConviteQuery("token-do-link"), CancellationToken.None)).Value;

        dados.Should().BeEquivalentTo(new DadosConvite("EXEMPLO", "carlos", "Carlos", 8, 128, _agora.AddHours(72)));
    }

    [Theory]
    [InlineData("outro-token")]
    [InlineData("token-do-link")]
    public async Task ConsultarConvite_InexistenteOuVencido_LinkInvalido(string token)
    {
        var (acesso, _) = Pendente();
        ConviteValido(acesso);
        _relogio.Advance(TimeSpan.FromHours(72));

        (await new ConsultarConviteHandler(_sessoes, _acessos, _gestao, _parametros, _relogio)
            .Handle(new ConsultarConviteQuery(token), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.LinkInvalido);
    }

    private AtivarHandler Ativar => new(_sessoes, _acessos, _hash, _comuns, _parametros, _correlacao, _origem, _relogio);

    [Fact]
    public async Task Ativar_DefineSenhaConfirmaEmailAtivaEUsaOLink()
    {
        var (acesso, pessoa) = Pendente();
        var token = ConviteValido(acesso);

        var resultado = await Ativar.Handle(new AtivarCommand("token-do-link", "cavalo bateria"), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        acesso.Situacao.Should().Be(SituacaoAcesso.Ativo);
        pessoa.EmailConfirmado.Should().BeTrue();
        pessoa.HashSenha.Should().Be("hash:cavalo bateria");
        token.UsadoEm.Should().Be(_agora);
        _sessoes.Received(1).Registrar(Arg.Is<RegistroAutenticacao>(r => r.Evento == EventoAutenticacao.ConviteAceito));
    }

    [Fact]
    public async Task Ativar_SenhaComum_ValidacaoSemUsarOLink()
    {
        var (acesso, _) = Pendente();
        var token = ConviteValido(acesso);

        var resultado = await Ativar.Handle(new AtivarCommand("token-do-link", "123456789"), CancellationToken.None);

        resultado.Error!.Campos.Should().ContainKey("novaSenha");
        token.UsadoEm.Should().BeNull();
    }

    [Fact]
    public async Task Ativar_LinkDeRedefinicao_LinkInvalido()
    {
        var (acesso, _) = Pendente();
        var token = TokenUsoUnico.Criar(acesso.Id, FinalidadeToken.RedefinicaoSenha, "token-do-link", _agora, TimeSpan.FromHours(1));
        _sessoes.ObterTokenAsync(TokenUsoUnico.Hash("token-do-link"), Arg.Any<CancellationToken>()).Returns(token);

        (await Ativar.Handle(new AtivarCommand("token-do-link", "cavalo bateria"), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.LinkInvalido);
    }

    private TrocarSenhaHandler Trocar => new(_sessoes, _acessos, _hash, _comuns, _parametros, _revogacao, _correlacao, _origem, _relogio);

    private SessaoLogin Sessao(Acesso acesso, EtapaLogin? etapa)
    {
        var sessao = SessaoLogin.Iniciar(acesso.Id, etapa, null, null, _agora);
        _sessoes.ObterSessaoAsync(sessao.Id, Arg.Any<CancellationToken>()).Returns(sessao);
        return sessao;
    }

    [Fact]
    public async Task TrocarSenha_EtapaObrigatoria_SemSenhaAtual_ConcluiAtivaERevogaAsOutras()
    {
        var (acesso, pessoa) = Pendente(email: null);
        pessoa.DefinirSenhaProvisoria("hash:provisoria1", _agora.AddHours(72));
        var sessao = Sessao(acesso, EtapaLogin.TrocarSenha);

        var resultado = await Trocar.Handle(new TrocarSenhaCommand(sessao.Id, null, "cavalo bateria"), CancellationToken.None);

        resultado.Value.Etapa.Should().BeNull();
        sessao.Concluida.Should().BeTrue();
        pessoa.PrecisaTrocarSenha.Should().BeFalse();
        acesso.Situacao.Should().Be(SituacaoAcesso.Ativo);
        await _revogacao.Received(1).RevogarAsync(Arg.Is<Revogacao>(r => r.AcessoId == acesso.Id && r.Exceto == sessao.Id && r.Motivo == MotivoRevogacao.SenhaTrocada), Arg.Any<CancellationToken>());
        _sessoes.Received(1).Registrar(Arg.Is<RegistroAutenticacao>(r => r.Evento == EventoAutenticacao.SenhaTrocada));
    }

    [Fact]
    public async Task TrocarSenha_IgualAProvisoria_Validacao()
    {
        var (acesso, pessoa) = Pendente(email: null);
        pessoa.DefinirSenhaProvisoria("hash:provisoria-abc", _agora.AddHours(72));
        var sessao = Sessao(acesso, EtapaLogin.TrocarSenha);

        var resultado = await Trocar.Handle(new TrocarSenhaCommand(sessao.Id, null, "provisoria-abc"), CancellationToken.None);

        resultado.Error!.Campos.Should().ContainKey("novaSenha");
        pessoa.PrecisaTrocarSenha.Should().BeTrue();
    }

    [Fact]
    public async Task TrocarSenha_Voluntaria_ExigeASenhaAtualCerta()
    {
        var (acesso, pessoa) = Pendente();
        pessoa.DefinirSenha("hash:atual-da-pessoa");
        acesso.Ativar(_agora);
        var sessao = Sessao(acesso, null);

        (await Trocar.Handle(new TrocarSenhaCommand(sessao.Id, null, "cavalo bateria"), CancellationToken.None))
            .Error!.Campos.Should().ContainKey("senhaAtual");
        (await Trocar.Handle(new TrocarSenhaCommand(sessao.Id, "errada", "cavalo bateria"), CancellationToken.None))
            .Error!.Campos.Should().ContainKey("senhaAtual");
        (await Trocar.Handle(new TrocarSenhaCommand(sessao.Id, "atual-da-pessoa", "cavalo bateria"), CancellationToken.None))
            .IsSuccess.Should().BeTrue();
        pessoa.HashSenha.Should().Be("hash:cavalo bateria");
    }

    [Fact]
    public async Task TrocarSenha_EtapaDeCodigoPendente_NaoAutorizado()
    {
        var (acesso, _) = Pendente();
        var sessao = Sessao(acesso, EtapaLogin.CodigoEmail);

        (await Trocar.Handle(new TrocarSenhaCommand(sessao.Id, null, "cavalo bateria"), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);
    }
}

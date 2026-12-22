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

/// <summary>US6 (spec 003, T071, FR-014, FR-024, FR-025): esqueci a senha e redefinição.</summary>
public sealed class RedefinicaoSenhaHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly EmpresaConsulta _empresa = new(Guid.CreateVersion7(), "EXEMPLO", "Exemplo Ltda", true);

    private readonly IGestaoConsulta _gestao = Substitute.For<IGestaoConsulta>();
    private readonly IAcessoRepositorio _acessos = Substitute.For<IAcessoRepositorio>();
    private readonly ISessaoRepositorio _sessoes = Substitute.For<ISessaoRepositorio>();
    private readonly IGeradorSegredo _gerador = Substitute.For<IGeradorSegredo>();
    private readonly IFilaEmail _fila = Substitute.For<IFilaEmail>();
    private readonly IEnderecosLogin _enderecos = Substitute.For<IEnderecosLogin>();
    private readonly IHashSenha _hash = Substitute.For<IHashSenha>();
    private readonly ISenhasComuns _comuns = Substitute.For<ISenhasComuns>();
    private readonly IParametros _parametros = Substitute.For<IParametros>();
    private readonly IRevogacaoSessoes _revogacao = Substitute.For<IRevogacaoSessoes>();
    private readonly ICorrelacao _correlacao = Substitute.For<ICorrelacao>();
    private readonly IOrigemRequest _origem = Substitute.For<IOrigemRequest>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    public RedefinicaoSenhaHandlerTests()
    {
        _gestao.ObterEmpresaPorCodigoAsync("EXEMPLO", Arg.Any<CancellationToken>()).Returns(_empresa);
        _gerador.TokenLink().Returns("token-do-link");
        _enderecos.RedefinirSenha("token-do-link").Returns("https://login.teste/redefinir-senha?token=token-do-link");
        _parametros.ObterAsync<int>("auth.senha.tamanhoMinimo", Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(8);
        _hash.Gerar(Arg.Any<string>()).Returns(c => $"hash:{c.Arg<string>()}");
        _sessoes.TokensValidosAsync(Arg.Any<Guid>(), Arg.Any<FinalidadeToken>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([]);
    }

    private EsqueciSenhaHandler Esqueci => new(_gestao, _acessos, _sessoes, _gerador, _fila, _enderecos, _relogio);

    private RedefinirSenhaHandler Redefinir => new(_sessoes, _acessos, _hash, _comuns, _parametros, _revogacao, _correlacao, _origem, _relogio);

    private (Acesso Acesso, Pessoa Pessoa) Cadastrar(string? email = "joana@exemplo.test", bool confirmado = true, bool ativo = true)
    {
        var pessoa = Pessoa.Criar("Joana", email, false, _agora).Value;
        pessoa.DefinirSenha("hash:antiga");
        if (confirmado)
        {
            pessoa.ConfirmarEmail();
        }

        var acesso = Acesso.Criar(pessoa, _empresa.Id, Usuario.Criar("joana").Value, Cargo.Colaborador, [Guid.CreateVersion7()], ["CRM"], ["CRM", "TARSYSBOT"], _agora).Value;
        if (ativo)
        {
            acesso.Ativar(_agora);
        }

        _acessos.ObterPorUsuarioAsync(_empresa.Id, "joana", Arg.Any<CancellationToken>()).Returns((acesso, pessoa));
        _acessos.ObterAsync(acesso.Id, Arg.Any<CancellationToken>()).Returns((acesso, pessoa));
        return (acesso, pessoa);
    }

    private TokenUsoUnico Link(Acesso acesso, FinalidadeToken finalidade = FinalidadeToken.RedefinicaoSenha)
    {
        var token = TokenUsoUnico.Criar(acesso.Id, finalidade, "token-do-link", _relogio.GetUtcNow(), TimeSpan.FromHours(1));
        _sessoes.ObterTokenAsync(TokenUsoUnico.Hash("token-do-link"), Arg.Any<CancellationToken>()).Returns(token);
        return token;
    }

    [Fact]
    public async Task Esqueci_ComEmailConfirmado_CriaLinkDeUmaHoraEEnfileiraOEmail()
    {
        var (acesso, _) = Cadastrar();

        (await Esqueci.Handle(new EsqueciSenhaCommand("EXEMPLO", "joana"), CancellationToken.None)).IsSuccess.Should().BeTrue();

        _sessoes.Received(1).Adicionar(Arg.Is<TokenUsoUnico>(t =>
            t.AcessoId == acesso.Id && t.Finalidade == FinalidadeToken.RedefinicaoSenha && t.ExpiraEm == _agora.AddHours(1)));
        _fila.Received(1).Enfileirar(Arg.Is<MensagemEmail>(m =>
            m.Assunto == ModelosEmail.AssuntoRedefinicao && m.Texto.Contains("https://login.teste/redefinir-senha?token=token-do-link")));
    }

    [Fact]
    public async Task Esqueci_LinkAnteriorEInvalidado()
    {
        var (acesso, _) = Cadastrar();
        var anterior = TokenUsoUnico.Criar(acesso.Id, FinalidadeToken.RedefinicaoSenha, "outro", _agora.AddMinutes(-5), TimeSpan.FromHours(1));
        _sessoes.TokensValidosAsync(acesso.Id, FinalidadeToken.RedefinicaoSenha, _agora, Arg.Any<CancellationToken>()).Returns([anterior]);

        await Esqueci.Handle(new EsqueciSenhaCommand("EXEMPLO", "joana"), CancellationToken.None);

        anterior.Valido(_agora).Should().BeFalse();
    }

    [Theory]
    [InlineData("NAOEXISTE", "joana", "joana@exemplo.test", true, true)]
    [InlineData("EXEMPLO", "outra", "joana@exemplo.test", true, true)]
    [InlineData("EXEMPLO", "joana", null, false, true)]
    [InlineData("EXEMPLO", "joana", "joana@exemplo.test", false, true)]
    [InlineData("EXEMPLO", "joana", "joana@exemplo.test", true, false)]
    public async Task Esqueci_SemAcessoAtivoComEmailConfirmado_SucessoSemLink(string empresa, string usuario, string? email, bool confirmado, bool ativo)
    {
        Cadastrar(email, confirmado, ativo);

        (await Esqueci.Handle(new EsqueciSenhaCommand(empresa, usuario), CancellationToken.None)).IsSuccess.Should().BeTrue("a resposta é sempre a mesma");

        _sessoes.DidNotReceive().Adicionar(Arg.Any<TokenUsoUnico>());
        _fila.DidNotReceive().Enfileirar(Arg.Any<MensagemEmail>());
    }

    [Fact]
    public async Task Redefinir_TrocaUsaDesbloqueiaRevogaERegistra()
    {
        var (acesso, pessoa) = Cadastrar();
        for (var i = 0; i < 5; i++)
        {
            pessoa.RegistrarErroDeSenha(_agora, 5, 15);
        }

        var token = Link(acesso);

        (await Redefinir.Handle(new RedefinirSenhaCommand("token-do-link", "lua verde praia"), CancellationToken.None)).IsSuccess.Should().BeTrue();

        pessoa.HashSenha.Should().Be("hash:lua verde praia");
        pessoa.Bloqueada(_agora).Should().BeFalse("redefinir desbloqueia");
        token.Valido(_agora).Should().BeFalse("uso único");
        await _revogacao.Received(1).RevogarAsync(Arg.Is<Revogacao>(r => r.AcessoId == acesso.Id && r.Exceto == null && r.Motivo == MotivoRevogacao.SenhaRedefinida), Arg.Any<CancellationToken>());
        _sessoes.Received(1).Registrar(Arg.Is<RegistroAutenticacao>(r => r.Evento == EventoAutenticacao.SenhaRedefinida && r.AcessoId == acesso.Id));
    }

    [Fact]
    public async Task Redefinir_LinkVencidoDeConviteOuAcessoDesativado_LinkInvalido()
    {
        var (acesso, _) = Cadastrar();
        Link(acesso);
        _relogio.Advance(TimeSpan.FromMinutes(61));
        (await Redefinir.Handle(new RedefinirSenhaCommand("token-do-link", "lua verde praia"), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.LinkInvalido, "vencido");

        Link(acesso, FinalidadeToken.Convite);
        (await Redefinir.Handle(new RedefinirSenhaCommand("token-do-link", "lua verde praia"), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.LinkInvalido, "link de convite não redefine");

        Link(acesso);
        acesso.Desativar(_relogio.GetUtcNow());
        (await Redefinir.Handle(new RedefinirSenhaCommand("token-do-link", "lua verde praia"), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.LinkInvalido, "desativado");
        await _revogacao.DidNotReceive().RevogarAsync(Arg.Any<Revogacao>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Redefinir_SenhaFraca_ValidacaoSemUsarOLink()
    {
        var (acesso, _) = Cadastrar();
        var token = Link(acesso);

        var resultado = await Redefinir.Handle(new RedefinirSenhaCommand("token-do-link", "curta"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
        token.Valido(_agora).Should().BeTrue();
    }
}

using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>T045 (spec 003, FR-030, FR-031, FR-031a): acessos mantidos pelo staff.</summary>
public sealed class AcessosHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly EmpresaConsulta _empresa = new(Guid.CreateVersion7(), "EXEMPLO", "Exemplo", true);
    private static readonly EmpresaConsulta _tarsys = new(IGestaoConsulta.IdEmpresaTarsys, "TARSYS", "Tarsys", true);
    private static readonly Guid _loja = Guid.CreateVersion7();

    private readonly IAcessoRepositorio _acessos = Substitute.For<IAcessoRepositorio>();
    private readonly IGestaoConsulta _gestao = Substitute.For<IGestaoConsulta>();
    private readonly IConvites _convites = Substitute.For<IConvites>();
    private readonly ICatalogoProdutos _catalogo = Substitute.For<ICatalogoProdutos>();
    private static readonly string[] _soCrm = ["CRM"];
    private readonly IRevogacaoSessoes _revogacao = Substitute.For<IRevogacaoSessoes>();
    private readonly IGeradorSegredo _gerador = Substitute.For<IGeradorSegredo>();
    private readonly IHashSenha _hash = Substitute.For<IHashSenha>();
    private readonly IParametros _parametros = Substitute.For<IParametros>();
    private readonly IConsultasAcessos _consultas = Substitute.For<IConsultasAcessos>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    public AcessosHandlerTests()
    {
        _gestao.ObterEmpresaAsync(_empresa.Id, Arg.Any<CancellationToken>()).Returns(_empresa);
        _gestao.ObterEmpresaAsync(_tarsys.Id, Arg.Any<CancellationToken>()).Returns(_tarsys);
        _gestao.UnidadesAtivasAsync(_empresa.Id, Arg.Any<CancellationToken>()).Returns([_loja]);
        _gestao.LicencasNaoCanceladasAsync(_empresa.Id, Arg.Any<CancellationToken>()).Returns([new LicencaConsulta("CRM", "Trial", null)]);
        _catalogo.ListarAsync(Arg.Any<CancellationToken>()).Returns([new ProdutoCatalogo("CRM", "Tarsys CRM", true, "CRM."), new ProdutoCatalogo("TARSYSBOT", "TarsysBot", true, "BOT.")]);
        _convites.EnviarAsync(Arg.Any<Acesso>(), Arg.Any<Pessoa>(), Arg.Any<CancellationToken>()).Returns(Result<Unit>.Success(Unit.Value));
        _gerador.SenhaProvisoria().Returns("k7mq3vxa9ret");
        _hash.Gerar(Arg.Any<string>()).Returns(c => $"hash:{c.Arg<string>()}");
        _parametros.ObterAsync<int>("auth.senhaProvisoria.validadeHoras", Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(72);
        _gestao.LimitesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, LimitesConsulta>());
        _consultas.ContarPorProdutoAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<string, int>());
    }

    private ResolvedorAtor Resolvedor => new(_acessos, _gestao);

    private VagasDeUsuario Vagas => new(Substitute.For<ITravaLimites>(), _gestao, _consultas, Substitute.For<IRegistroCasoDeUso>());

    private CriarAcessoHandler Criar => new(_acessos, _gestao, _convites, Resolvedor, Vagas, _catalogo, _relogio);

    private static CriarAcessoCommand Comando(string cargo = "Colaborador", string? email = null, Guid[]? unidades = null,
        string[]? produtos = null, Guid? empresa = null) =>
        new(empresa ?? _empresa.Id, "Carlos Lima", "carlos", email, cargo, unidades ?? [_loja], produtos ?? ["CRM"], false, Solicitante.Staff);

    [Fact]
    public async Task Criar_EmpresaDesativada_RegraNegocioSemGravar()
    {
        var desativada = new EmpresaConsulta(Guid.CreateVersion7(), "PAROU", "Parou", false);
        _gestao.ObterEmpresaAsync(desativada.Id, Arg.Any<CancellationToken>()).Returns(desativada);

        var resultado = await Criar.Handle(Comando(empresa: desativada.Id), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        _acessos.DidNotReceive().Adicionar(Arg.Any<Pessoa>(), Arg.Any<Acesso>());
    }

    [Fact]
    public async Task Criar_ColaboradorSemEmail_PendenteSemConvite()
    {
        var resultado = await Criar.Handle(Comando(), CancellationToken.None);

        resultado.Value.Situacao.Should().Be("Pendente");
        _acessos.Received(1).Adicionar(Arg.Any<Pessoa>(), Arg.Is<Acesso>(a => a.Id == resultado.Value.Id && a.Usuario == "carlos"));
        await _convites.DidNotReceive().EnviarAsync(Arg.Any<Acesso>(), Arg.Any<Pessoa>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Criar_ComEmail_MandaOConvite()
    {
        await Criar.Handle(Comando(email: "carlos@exemplo.test"), CancellationToken.None);

        await _convites.Received(1).EnviarAsync(Arg.Any<Acesso>(), Arg.Is<Pessoa>(p => p.Email == "carlos@exemplo.test"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Criar_DefinirAdministradorSemProdutos_RecebeOsDeLicencaNaoCanceladaETodasAsUnidades()
    {
        Acesso? criado = null;
        _acessos.Adicionar(Arg.Any<Pessoa>(), Arg.Do<Acesso>(a => criado = a));

        await Criar.Handle(Comando("Administrador", "dono@exemplo.test", unidades: [], produtos: []), CancellationToken.None);

        criado!.Produtos.Should().Equal("CRM");
        criado.TodasAsUnidades.Should().BeTrue();
    }

    [Fact]
    public async Task Criar_UsuarioRepetido_UsuarioDuplicado()
    {
        _acessos.UsuarioExisteAsync(_empresa.Id, "carlos", Arg.Any<CancellationToken>()).Returns(true);

        (await Criar.Handle(Comando(), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.UsuarioDuplicado);
    }

    [Fact]
    public async Task Criar_UnidadeDeOutraEmpresaOuInativa_RegraNegocio() =>
        (await Criar.Handle(Comando(unidades: [Guid.CreateVersion7()]), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);

    [Fact]
    public async Task Criar_ProdutoSemLicenca_RegraNegocio() =>
        (await Criar.Handle(Comando(produtos: ["TARSYSBOT"]), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);

    [Fact]
    public async Task Criar_GerenteSemEmail_Validacao() =>
        (await Criar.Handle(Comando("Gerente"), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Validacao);

    [Fact]
    public async Task Criar_StaffForaDaTarsys_OuClienteNaTarsys_RegraNegocio()
    {
        (await Criar.Handle(Comando("StaffTarsys", "x@exemplo.test", produtos: ["BACKOFFICE"]), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        (await Criar.Handle(Comando("Colaborador", empresa: _tarsys.Id), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
    }

    [Fact]
    public async Task Criar_EmpresaInexistente_NaoEncontrado() =>
        (await Criar.Handle(Comando(empresa: Guid.CreateVersion7()), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);

    private (Acesso Acesso, Pessoa Pessoa) Existente(Cargo cargo, bool ativo = true)
    {
        var pessoa = Pessoa.Criar("Ana", "ana@exemplo.test", false, _agora).Value;
        pessoa.DefinirSenha("hash");
        var acesso = Acesso.Criar(pessoa, _empresa.Id, Usuario.Criar("ana").Value, cargo, [_loja], ["CRM"], ["CRM", "TARSYSBOT"], _agora).Value;
        if (ativo)
        {
            acesso.Ativar(_agora);
        }

        _acessos.ObterAsync(acesso.Id, Arg.Any<CancellationToken>()).Returns((acesso, pessoa));
        return (acesso, pessoa);
    }

    private EditarAcessoHandler Editar => new(_acessos, _gestao, _revogacao, Resolvedor, Vagas, _catalogo, _relogio);

    private MudarSituacaoAcessoHandler Mudar => new(_acessos, _revogacao, Resolvedor, Vagas, _relogio);

    [Fact]
    public async Task Editar_MudaCargoEUnidades_RevogaAsSessoesEConfereAVersao()
    {
        var (acesso, _) = Existente(Cargo.Colaborador);

        var resultado = await Editar.Handle(new EditarAcessoCommand(_empresa.Id, acesso.Id, new DadosPessoaAcesso("Ana Souza", "ana@exemplo.test", false), "Gerente",
            [_loja], ["CRM"], "7", Solicitante.Staff), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        acesso.Cargo.Should().Be(Cargo.Gerente);
        _acessos.Received(1).DefinirVersaoEsperada(acesso, 7u);
        await _revogacao.Received(1).RevogarAsync(Arg.Is<Revogacao>(r => r.AcessoId == acesso.Id && r.Exceto == null && r.Motivo == MotivoRevogacao.AcessoAlterado && r.ProdutosAvisar.SequenceEqual(_soCrm)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Editar_AcessoDeOutraEmpresa_NaoEncontrado()
    {
        var (acesso, _) = Existente(Cargo.Colaborador);

        (await Editar.Handle(new EditarAcessoCommand(Guid.CreateVersion7(), acesso.Id, new DadosPessoaAcesso("Ana", null, false), "Colaborador", [_loja], ["CRM"], "1", Solicitante.Staff),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
    }

    [Fact]
    public async Task UltimoAdministradorAtivo_NaoRebaixaNemDesativa()
    {
        var (admin, _) = Existente(Cargo.Administrador);
        _acessos.ContarAdministradoresAtivosAsync(_empresa.Id, Arg.Any<CancellationToken>()).Returns(1);

        (await Editar.Handle(new EditarAcessoCommand(_empresa.Id, admin.Id, new DadosPessoaAcesso("Ana", "ana@exemplo.test", false), "Gerente", [_loja], ["CRM"], "1", Solicitante.Staff),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.CargoNaoPermitido);
        (await Mudar.Handle(new MudarSituacaoAcessoCommand(_empresa.Id, admin.Id, "desativar", Solicitante.Staff), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.CargoNaoPermitido);
        await _acessos.Received().TravarEmpresaAsync(_empresa.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Desativar_RevogaEReativar_VoltaAtivo()
    {
        var (acesso, _) = Existente(Cargo.Colaborador);

        (await Mudar.Handle(new MudarSituacaoAcessoCommand(_empresa.Id, acesso.Id, "desativar", Solicitante.Staff), CancellationToken.None)).IsSuccess.Should().BeTrue();
        acesso.Situacao.Should().Be(SituacaoAcesso.Desativado);
        await _revogacao.Received(1).RevogarAsync(Arg.Is<Revogacao>(r => r.AcessoId == acesso.Id && r.Exceto == null && r.Motivo == MotivoRevogacao.AcessoDesativado && r.ProdutosAvisar.SequenceEqual(_soCrm)), Arg.Any<CancellationToken>());

        (await Mudar.Handle(new MudarSituacaoAcessoCommand(_empresa.Id, acesso.Id, "reativar", Solicitante.Staff), CancellationToken.None)).IsSuccess.Should().BeTrue();
        acesso.Situacao.Should().Be(SituacaoAcesso.Ativo);
    }

    [Fact]
    public async Task SenhaProvisoria_GeradaUmaVezComValidadeERevoga()
    {
        var (acesso, pessoa) = Existente(Cargo.Colaborador);

        var resultado = await new GerarSenhaProvisoriaHandler(_acessos, _gerador, _hash, _parametros, _revogacao, Resolvedor, _relogio)
            .Handle(new GerarSenhaProvisoriaCommand(_empresa.Id, acesso.Id, Solicitante.Staff), CancellationToken.None);

        resultado.Value.Should().Be(new SenhaProvisoriaGerada("k7mq3vxa9ret", _agora.AddHours(72)));
        pessoa.HashSenha.Should().Be("hash:k7mq3vxa9ret");
        pessoa.PrecisaTrocarSenha.Should().BeTrue();
        await _revogacao.Received(1).RevogarAsync(Arg.Is<Revogacao>(r => r.AcessoId == acesso.Id && r.Exceto == null && r.Motivo == MotivoRevogacao.SenhaProvisoria && r.ProdutosAvisar.SequenceEqual(_soCrm)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SenhaProvisoria_AcessoDesativado_Conflito()
    {
        var (acesso, _) = Existente(Cargo.Colaborador);
        acesso.Desativar(_agora);

        (await new GerarSenhaProvisoriaHandler(_acessos, _gerador, _hash, _parametros, _revogacao, Resolvedor, _relogio)
            .Handle(new GerarSenhaProvisoriaCommand(_empresa.Id, acesso.Id, Solicitante.Staff), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Conflito);
    }

    [Fact]
    public async Task CriarStaff_ComStaffAtivo_Conflito()
    {
        _acessos.ExisteStaffAtivoAsync(Arg.Any<CancellationToken>()).Returns(true);

        (await new CriarStaffHandler(_acessos, _gestao, _convites, _relogio).Handle(new CriarStaffCommand("Lucas", "lucas", "lucas@exemplo.test"),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Conflito);
    }

    [Fact]
    public async Task CriarStaff_SemStaff_CriaNaTarsysComBackofficeEMandaConvite()
    {
        Acesso? criado = null;
        _acessos.Adicionar(Arg.Any<Pessoa>(), Arg.Do<Acesso>(a => criado = a));

        var resultado = await new CriarStaffHandler(_acessos, _gestao, _convites, _relogio)
            .Handle(new CriarStaffCommand("Lucas", "lucas", "lucas@exemplo.test"), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        criado!.EmpresaId.Should().Be(IGestaoConsulta.IdEmpresaTarsys);
        criado.Cargo.Should().Be(Cargo.StaffTarsys);
        criado.Produtos.Should().Equal("BACKOFFICE");
        await _convites.Received(1).EnviarAsync(criado, Arg.Any<Pessoa>(), Arg.Any<CancellationToken>());
    }
}

using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>T023 (spec 003, FR-018): regras do authorize por cliente (produto liberado, licença, cargo).</summary>
public sealed class EmitirTokenHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid _empresaId = Guid.CreateVersion7();
    private static readonly Guid _loja = Guid.CreateVersion7();

    private readonly ISessaoRepositorio _sessoes = Substitute.For<ISessaoRepositorio>();
    private readonly IAcessoRepositorio _acessos = Substitute.For<IAcessoRepositorio>();
    private readonly IGestaoConsulta _gestao = Substitute.For<IGestaoConsulta>();
    private readonly IParametros _parametros = Substitute.For<IParametros>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    public EmitirTokenHandlerTests()
    {
        _parametros.ObterAsync<int>(ParametrosAuth.TokenAcessoMinutos, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(10);
        _parametros.ObterAsync<int>(ParametrosAuth.ColaboradorOciosoMinutos, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(120);
        _parametros.ObterAsync<int>(ParametrosAuth.ColaboradorMaximoHoras, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(12);
        _parametros.ObterAsync<int>(ParametrosAuth.PrivilegiadaOciosoMinutos, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(30);
        _parametros.ObterAsync<int>(ParametrosAuth.PrivilegiadaMaximoHoras, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(12);
    }

    private EmitirTokenHandler Handler => new(_sessoes, _acessos, _gestao, _parametros, _relogio,
        Substitute.For<ISessaoSuporteRepositorio>(), Substitute.For<IOrigemRequest>(), Substitute.For<ICorrelacao>(), new ClientesDeTeste(), new Gestao.CatalogoDeTeste());

    private SessaoLogin Preparar(Cargo cargo, string[] produtos, string? statusLicenca = "Trial", bool empresaAtiva = true,
        EtapaLogin? etapa = null, string produtoLicenca = "CRM")
    {
        var pessoa = Pessoa.Criar("Joana", "joana@exemplo.test", false, _agora).Value;
        pessoa.DefinirSenha("hash");
        var acesso = Acesso.Criar(pessoa, _empresaId, Usuario.Criar("joana").Value, cargo, [_loja], produtos, ["CRM", "TARSYSBOT", "CAMPO"], _agora).Value;
        acesso.Ativar(_agora);
        var sessao = SessaoLogin.Iniciar(acesso.Id, etapa, null, null, _agora);
        if (etapa is null && pessoa.ExigeCodigo(cargo))
        {
            sessao.ConcluirCodigo(null);
        }

        _sessoes.ObterSessaoAsync(sessao.Id, Arg.Any<CancellationToken>()).Returns(sessao);
        _acessos.ObterAsync(acesso.Id, Arg.Any<CancellationToken>()).Returns((acesso, pessoa));
        _gestao.ObterEmpresaAsync(_empresaId, Arg.Any<CancellationToken>()).Returns(new EmpresaConsulta(_empresaId, "EXEMPLO", "Exemplo", empresaAtiva));
        _gestao.UnidadesAtivasAsync(_empresaId, Arg.Any<CancellationToken>()).Returns([_loja]);
        _gestao.LicencaNaoCanceladaAsync(_empresaId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((LicencaConsulta?)null);
        if (statusLicenca is not null)
        {
            _gestao.LicencaNaoCanceladaAsync(_empresaId, produtoLicenca, Arg.Any<CancellationToken>())
                .Returns(new LicencaConsulta(produtoLicenca, statusLicenca, _agora.AddDays(-1)));
        }

        return sessao;
    }

    [Theory]
    [InlineData("Trial")]
    [InlineData("Ativa")]
    [InlineData("Suspensa")]
    public async Task Crm_ColaboradorComCrmELicencaNaoCancelada_DevolveOsDadosDoToken(string status)
    {
        var sessao = Preparar(Cargo.Colaborador, ["CRM"], status);

        var resultado = await Handler.Handle(new EmitirTokenCommand(sessao.Id, "crm-web"), CancellationToken.None);

        var dados = resultado.Value;
        dados.Audiencia.Should().Be("CRM");
        dados.AcessoId.Should().Be(sessao.AcessoId);
        dados.EmpresaId.Should().Be(_empresaId);
        dados.Cargo.Should().Be("Colaborador");
        dados.Usuario.Should().Be("joana");
        dados.Nome.Should().Be("Joana");
        dados.Unidades.Should().Equal(_loja);
        dados.Amr.Should().Equal("pwd");
        dados.ValidadeAccessToken.Should().Be(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task Crm_ProdutoNaoLiberado_Proibido() =>
        (await Handler.Handle(new EmitirTokenCommand(Preparar(Cargo.Colaborador, ["TARSYSBOT"], produtoLicenca: "TARSYSBOT").Id, "crm-web"),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Proibido);

    [Fact]
    public async Task Crm_LicencaCanceladaOuInexistente_Proibido() =>
        (await Handler.Handle(new EmitirTokenCommand(Preparar(Cargo.Colaborador, ["CRM"], statusLicenca: null).Id, "crm-web"),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Proibido);

    [Theory]
    [InlineData("BACKOFFICE")]
    [InlineData("APAGADO")]
    public async Task Cliente_ProdutoForaDoCatalogoOuNaoLicenciavel_Proibido(string produto)
    {
        var sessao = Preparar(Cargo.Colaborador, ["CRM"]);
        var clientes = Substitute.For<IClientesProduto>();
        clientes.ProdutoDoFront("novo-web").Returns(produto);
        var handler = new EmitirTokenHandler(_sessoes, _acessos, _gestao, _parametros, _relogio, Substitute.For<ISessaoSuporteRepositorio>(),
            Substitute.For<IOrigemRequest>(), Substitute.For<ICorrelacao>(), clientes, new Gestao.CatalogoDeTeste());

        (await handler.Handle(new EmitirTokenCommand(sessao.Id, "novo-web"), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Proibido);
    }

    [Theory]
    [InlineData(Cargo.Colaborador, "backoffice-web")]
    [InlineData(Cargo.Administrador, "backoffice-web")]
    [InlineData(Cargo.Colaborador, "conta-web")]
    [InlineData(Cargo.Colaborador, "cliente-desconhecido")]
    public async Task CargoNaoPermitidoNoCliente_Proibido(Cargo cargo, string cliente) =>
        (await Handler.Handle(new EmitirTokenCommand(Preparar(cargo, ["CRM"]).Id, cliente), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.Proibido);

    [Fact]
    public async Task Administrador_ContaWebEUnidadesTodas()
    {
        var sessao = Preparar(Cargo.Administrador, ["CRM"]);

        var dados = (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "conta-web"), CancellationToken.None)).Value;

        dados.Audiencia.Should().Be("BACKOFFICE");
        dados.Unidades.Should().BeNull("Administrador vale para todas (\"*\")");
        dados.Amr.Should().Equal("pwd", "otp");
    }

    [Fact]
    public async Task Staff_BackofficeWeb()
    {
        var sessao = Preparar(Cargo.StaffTarsys, ["BACKOFFICE"]);

        (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "backoffice-web"), CancellationToken.None)).Value.Audiencia.Should().Be("BACKOFFICE");
        (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "crm-web"), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Proibido);
    }

    [Fact]
    public async Task SessaoComEtapaPendente_NaoAutorizado() =>
        (await Handler.Handle(new EmitirTokenCommand(Preparar(Cargo.Colaborador, ["CRM"], etapa: EtapaLogin.TrocarSenha).Id, "crm-web"),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);

    [Fact]
    public async Task SessaoInexistente_NaoAutorizado() =>
        (await Handler.Handle(new EmitirTokenCommand(Guid.CreateVersion7(), "crm-web"), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);

    [Fact]
    public async Task EmpresaDesativada_NaoAutorizado() =>
        (await Handler.Handle(new EmitirTokenCommand(Preparar(Cargo.Colaborador, ["CRM"], empresaAtiva: false).Id, "crm-web"),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);

    [Theory]
    [InlineData(Cargo.Colaborador, 120, true)]
    [InlineData(Cargo.Colaborador, 121, false)]
    [InlineData(Cargo.Administrador, 30, true)]
    [InlineData(Cargo.Administrador, 31, false)]
    public async Task Ocioso_PeloCargo(Cargo cargo, int minutosParado, bool aceita)
    {
        var sessao = Preparar(cargo, ["CRM"]);
        _relogio.Advance(TimeSpan.FromMinutes(minutosParado));

        var resultado = await Handler.Handle(new EmitirTokenCommand(sessao.Id, cargo == Cargo.Administrador ? "conta-web" : "crm-web"), CancellationToken.None);

        resultado.IsSuccess.Should().Be(aceita);
        if (!aceita)
        {
            resultado.Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);
        }
    }

    [Fact]
    public async Task Maximo_MesmoRenovandoSemParar_CaiNoFimDoTurno()
    {
        var sessao = Preparar(Cargo.Colaborador, ["CRM"]);

        for (var i = 0; i < 7; i++)
        {
            _relogio.Advance(TimeSpan.FromMinutes(100));
            (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "crm-web"), CancellationToken.None)).IsSuccess.Should().BeTrue();
        }

        sessao.UltimaAtividadeEm.Should().Be(_relogio.GetUtcNow(), "cada token conta como atividade");
        _relogio.Advance(TimeSpan.FromMinutes(100));
        (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "crm-web"), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);
    }

    [Fact]
    public async Task Validades_DoRefreshEhOOciosoDoCargo()
    {
        var sessao = Preparar(Cargo.Colaborador, ["CRM"]);

        (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "crm-web"), CancellationToken.None)).Value.ValidadeRefreshToken
            .Should().Be(TimeSpan.FromMinutes(120));
    }

    [Fact]
    public async Task UnidadeDesativada_SaiDoToken()
    {
        var sessao = Preparar(Cargo.Colaborador, ["CRM"]);
        _gestao.UnidadesAtivasAsync(_empresaId, Arg.Any<CancellationToken>()).Returns([]);

        (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "crm-web"), CancellationToken.None)).Value.Unidades.Should().BeEmpty();
    }

    [Fact]
    public async Task Campo_ColaboradorComPerfil_RefreshEhOOciosoDoProduto()
    {
        var sessao = Preparar(Cargo.Colaborador, ["CAMPO"], produtoLicenca: "CAMPO");

        var dados = (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "campo-web"), CancellationToken.None)).Value;

        dados.ValidadeRefreshToken.Should().Be(TimeSpan.FromDays(7));
        dados.ValidadeAccessToken.Should().Be(TimeSpan.FromMinutes(10), "o token herda o padrão do Sistema");
    }

    [Fact]
    public async Task Campo_ParadoUmDia_AindaRenova()
    {
        var sessao = Preparar(Cargo.Colaborador, ["CAMPO"], produtoLicenca: "CAMPO");
        _relogio.Advance(TimeSpan.FromHours(25));

        (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "campo-web"), CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Campo_PassouDosTrintaDias_NaoAutorizado()
    {
        var sessao = Preparar(Cargo.Colaborador, ["CAMPO"], produtoLicenca: "CAMPO");

        // 720 h exatas ainda valem (Ativa usa <=): cinco renovações de 6 dias passam; a sexta passa do máximo.
        for (var i = 0; i < 5; i++)
        {
            _relogio.Advance(TimeSpan.FromDays(6));
            (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "campo-web"), CancellationToken.None)).IsSuccess.Should().BeTrue();
        }

        _relogio.Advance(TimeSpan.FromDays(6));
        (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "campo-web"), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);
    }

    [Fact]
    public async Task Campo_PrivilegiadoSemPerfilDoCargo_HerdaOsTemposDeHoje()
    {
        var sessao = Preparar(Cargo.Administrador, ["CAMPO"], produtoLicenca: "CAMPO");

        (await Handler.Handle(new EmitirTokenCommand(sessao.Id, "campo-web"), CancellationToken.None)).Value.ValidadeRefreshToken
            .Should().Be(TimeSpan.FromMinutes(30));
    }
}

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
public sealed class ObterDadosTokenHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid _empresaId = Guid.CreateVersion7();
    private static readonly Guid _loja = Guid.CreateVersion7();

    private readonly ISessaoRepositorio _sessoes = Substitute.For<ISessaoRepositorio>();
    private readonly IAcessoRepositorio _acessos = Substitute.For<IAcessoRepositorio>();
    private readonly IGestaoConsulta _gestao = Substitute.For<IGestaoConsulta>();
    private readonly IParametros _parametros = Substitute.For<IParametros>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    public ObterDadosTokenHandlerTests() =>
        _parametros.ObterAsync<int>(ParametrosAuth.TokenAcessoMinutos, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(10);

    private ObterDadosTokenHandler Handler => new(_sessoes, _acessos, _gestao, _parametros, _relogio);

    private SessaoLogin Preparar(Cargo cargo, string[] produtos, string? statusLicenca = "Trial", bool empresaAtiva = true,
        EtapaLogin? etapa = null, string produtoLicenca = "CRM")
    {
        var pessoa = Pessoa.Criar("Joana", "joana@exemplo.test", false, _agora).Value;
        pessoa.DefinirSenha("hash");
        var acesso = Acesso.Criar(pessoa, _empresaId, Usuario.Criar("joana").Value, cargo, [_loja], produtos, _agora).Value;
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

        var resultado = await Handler.Handle(new ObterDadosTokenQuery(sessao.Id, "crm-web"), CancellationToken.None);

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
        (await Handler.Handle(new ObterDadosTokenQuery(Preparar(Cargo.Colaborador, ["TARSYSBOT"], produtoLicenca: "TARSYSBOT").Id, "crm-web"),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Proibido);

    [Fact]
    public async Task Crm_LicencaCanceladaOuInexistente_Proibido() =>
        (await Handler.Handle(new ObterDadosTokenQuery(Preparar(Cargo.Colaborador, ["CRM"], statusLicenca: null).Id, "crm-web"),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Proibido);

    [Theory]
    [InlineData(Cargo.Colaborador, "backoffice-web")]
    [InlineData(Cargo.Administrador, "backoffice-web")]
    [InlineData(Cargo.Colaborador, "conta-web")]
    [InlineData(Cargo.Colaborador, "cliente-desconhecido")]
    public async Task CargoNaoPermitidoNoCliente_Proibido(Cargo cargo, string cliente) =>
        (await Handler.Handle(new ObterDadosTokenQuery(Preparar(cargo, ["CRM"]).Id, cliente), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.Proibido);

    [Fact]
    public async Task Administrador_ContaWebEUnidadesTodas()
    {
        var sessao = Preparar(Cargo.Administrador, ["CRM"]);

        var dados = (await Handler.Handle(new ObterDadosTokenQuery(sessao.Id, "conta-web"), CancellationToken.None)).Value;

        dados.Audiencia.Should().Be("BACKOFFICE");
        dados.Unidades.Should().BeNull("Administrador vale para todas (\"*\")");
        dados.Amr.Should().Equal("pwd", "otp");
    }

    [Fact]
    public async Task Staff_BackofficeWeb()
    {
        var sessao = Preparar(Cargo.StaffTarsys, ["BACKOFFICE"]);

        (await Handler.Handle(new ObterDadosTokenQuery(sessao.Id, "backoffice-web"), CancellationToken.None)).Value.Audiencia.Should().Be("BACKOFFICE");
        (await Handler.Handle(new ObterDadosTokenQuery(sessao.Id, "crm-web"), CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.Proibido);
    }

    [Fact]
    public async Task SessaoComEtapaPendente_NaoAutorizado() =>
        (await Handler.Handle(new ObterDadosTokenQuery(Preparar(Cargo.Colaborador, ["CRM"], etapa: EtapaLogin.TrocarSenha).Id, "crm-web"),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);

    [Fact]
    public async Task SessaoInexistente_NaoAutorizado() =>
        (await Handler.Handle(new ObterDadosTokenQuery(Guid.CreateVersion7(), "crm-web"), CancellationToken.None))
            .Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);

    [Fact]
    public async Task EmpresaDesativada_NaoAutorizado() =>
        (await Handler.Handle(new ObterDadosTokenQuery(Preparar(Cargo.Colaborador, ["CRM"], empresaAtiva: false).Id, "crm-web"),
            CancellationToken.None)).Error!.Code.Should().Be(Error.Codigos.NaoAutorizado);

    [Fact]
    public async Task UnidadeDesativada_SaiDoToken()
    {
        var sessao = Preparar(Cargo.Colaborador, ["CRM"]);
        _gestao.UnidadesAtivasAsync(_empresaId, Arg.Any<CancellationToken>()).Returns([]);

        (await Handler.Handle(new ObterDadosTokenQuery(sessao.Id, "crm-web"), CancellationToken.None)).Value.Unidades.Should().BeEmpty();
    }
}

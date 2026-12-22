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
using Tarsys.Backoffice.Domain.Identidade.Suporte;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>T013 (spec 006, FR-008–FR-013; research R4, R5): o caminho de suporte do <see cref="EmitirTokenHandler"/>.</summary>
public sealed class EmitirTokenSuporteTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid _cliente = Guid.CreateVersion7();

    private readonly ISessaoRepositorio _sessoes = Substitute.For<ISessaoRepositorio>();
    private readonly IAcessoRepositorio _acessos = Substitute.For<IAcessoRepositorio>();
    private readonly IGestaoConsulta _gestao = Substitute.For<IGestaoConsulta>();
    private readonly IParametros _parametros = Substitute.For<IParametros>();
    private readonly ISessaoSuporteRepositorio _suportes = Substitute.For<ISessaoSuporteRepositorio>();
    private readonly IOrigemRequest _origem = Substitute.For<IOrigemRequest>();
    private readonly ICorrelacao _correlacao = Substitute.For<ICorrelacao>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    public EmitirTokenSuporteTests()
    {
        _parametros.ObterAsync<int>(ParametrosAuth.TokenAcessoMinutos, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(10);
        _parametros.ObterAsync<int>(ParametrosAuth.PrivilegiadaOciosoMinutos, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(30);
        _parametros.ObterAsync<int>(ParametrosAuth.PrivilegiadaMaximoHoras, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(12);
        _gestao.ObterEmpresaAsync(IGestaoConsulta.IdEmpresaTarsys, Arg.Any<CancellationToken>())
            .Returns(new EmpresaConsulta(IGestaoConsulta.IdEmpresaTarsys, "TARSYS", "Tarsys", true));
        _gestao.ObterEmpresaAsync(_cliente, Arg.Any<CancellationToken>()).Returns(new EmpresaConsulta(_cliente, "PILOTO", "Piloto", true));
        _gestao.LicencaNaoCanceladaAsync(_cliente, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(c => new LicencaConsulta((string)c[1], "Trial", null));
    }

    private EmitirTokenHandler Handler => new(_sessoes, _acessos, _gestao, _parametros, _relogio, _suportes, _origem, _correlacao,
        new ClientesDeTeste(), new Gestao.CatalogoDeTeste());

    private (SessaoLogin Login, Acesso Acesso) Logado(Cargo cargo = Cargo.StaffTarsys)
    {
        var empresa = cargo == Cargo.StaffTarsys ? IGestaoConsulta.IdEmpresaTarsys : _cliente;
        var pessoa = Pessoa.Criar("Ana Staff", "ana@tarsys.test", false, _agora).Value;
        var acesso = Acesso.Criar(pessoa, empresa, Usuario.Criar("ana").Value, cargo, cargo == Cargo.StaffTarsys ? [] : [Guid.CreateVersion7()],
            cargo == Cargo.StaffTarsys ? ["BACKOFFICE"] : ["TARSYSBOT"], ["CRM", "TARSYSBOT", "CAMPO"], _agora).Value;
        acesso.Ativar(_agora);
        var login = SessaoLogin.Iniciar(acesso.Id, null, null, null, _agora);
        login.ConcluirCodigo(null);
        _sessoes.ObterSessaoAsync(login.Id, Arg.Any<CancellationToken>()).Returns(login);
        _acessos.ObterAsync(acesso.Id, Arg.Any<CancellationToken>()).Returns((acesso, pessoa));
        return (login, acesso);
    }

    private SessaoSuporte Suporte(Guid staff, string produto = "TARSYSBOT", int minutos = 60)
    {
        var sessao = SessaoSuporte.Abrir(staff, "Ana Staff", _cliente, produto, "chamado 123: campanha parada", TimeSpan.FromMinutes(minutos), _agora).Value;
        _suportes.ObterAsync(sessao.Id, Arg.Any<CancellationToken>()).Returns(sessao);
        return sessao;
    }

    private Task<Result<DadosToken>> EmitirAsync(Guid login, string cliente, Guid suporte, bool entrada = false) =>
        Handler.Handle(new EmitirTokenCommand(login, cliente, suporte, entrada), CancellationToken.None);

    [Fact]
    public async Task Suporte_TokenDaEmpresaClienteComoAdministradorComTodasAsUnidades()
    {
        var (login, staff) = Logado();
        var suporte = Suporte(staff.Id);

        var dados = (await EmitirAsync(login.Id, "bot-web", suporte.Id)).Value;

        dados.AcessoId.Should().Be(staff.Id);
        dados.EmpresaId.Should().Be(_cliente);
        dados.Cargo.Should().Be("Administrador");
        dados.Unidades.Should().BeNull("unidades = \"*\"");
        dados.Audiencia.Should().Be("TARSYSBOT");
        dados.Amr.Should().Contain("otp");
        dados.ValidadeAccessToken.Should().Be(TimeSpan.FromMinutes(10));
        dados.Suporte.Should().Be(new DadosSuporte(suporte.Id, staff.Id, "Ana Staff"));
        await _gestao.Received().LicencaNaoCanceladaAsync(_cliente, "TARSYSBOT", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SemSuporte_StaffNoProduto_ContinuaRecusado()
    {
        var (login, _) = Logado();

        var resultado = await Handler.Handle(new EmitirTokenCommand(login.Id, "bot-web"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.Proibido, "o login normal não muda (SC-005)");
    }

    [Fact]
    public async Task Suporte_ProdutoComPerfilLongo_RefreshNaoPassaDoFimDoSuporte()
    {
        var (login, staff) = Logado();
        var suporte = Suporte(staff.Id, "CAMPO", minutos: 60);

        var dados = (await EmitirAsync(login.Id, "campo-web", suporte.Id)).Value;

        dados.ValidadeRefreshToken.Should().Be(TimeSpan.FromMinutes(60), "o perfil do produto daria 7 dias; o fim do suporte limita");
    }

    [Fact]
    public async Task Prazo_TokenERefreshNaoPassamDoFim()
    {
        var (login, staff) = Logado();
        var suporte = Suporte(staff.Id);
        _relogio.Advance(TimeSpan.FromMinutes(56));
        login.RegistrarAtividade(_relogio.GetUtcNow());

        var dados = (await EmitirAsync(login.Id, "bot-web", suporte.Id)).Value;

        dados.ValidadeAccessToken.Should().Be(TimeSpan.FromMinutes(4));
        dados.ValidadeRefreshToken.Should().Be(TimeSpan.FromMinutes(4));
    }

    [Fact]
    public async Task Entrada_RegistraSuporteEntrada_RenovacaoNao()
    {
        var (login, staff) = Logado();
        var suporte = Suporte(staff.Id);

        await EmitirAsync(login.Id, "bot-web", suporte.Id, entrada: false);
        _sessoes.DidNotReceive().Registrar(Arg.Any<RegistroAutenticacao>());

        await EmitirAsync(login.Id, "bot-web", suporte.Id, entrada: true);
        _sessoes.Received(1).Registrar(Arg.Is<RegistroAutenticacao>(r =>
            r.Evento == EventoAutenticacao.SuporteEntrada && r.SessaoSuporteId == suporte.Id && r.EmpresaId == _cliente && r.AcessoId == staff.Id));
    }

    private async Task Recusado(Guid login, string cliente, Guid suporte, string motivo)
    {
        var erro = (await EmitirAsync(login, cliente, suporte)).Error!;

        erro.Code.Should().Be(Error.Codigos.Proibido);
        erro.Message.Should().Be("Sessão de suporte inválida.", "a descrição não diz qual regra falhou");
        RecusaSuporte.Motivo(erro).Should().Be(motivo);
    }

    [Theory]
    [InlineData("backoffice-web")]
    [InlineData("conta-web")]
    public async Task ClienteQueNaoEProduto_Recusa(string cliente)
    {
        var (login, staff) = Logado();
        await Recusado(login.Id, cliente, Suporte(staff.Id).Id, "ClienteSemSuporte");
    }

    [Fact]
    public async Task QuemEstaLogadoNaoEStaff_Recusa()
    {
        var (login, admin) = Logado(Cargo.Administrador);
        await Recusado(login.Id, "bot-web", Suporte(admin.Id).Id, "NaoEStaff");
    }

    [Fact]
    public async Task SessaoInexistente_Recusa()
    {
        var (login, _) = Logado();
        await Recusado(login.Id, "bot-web", Guid.CreateVersion7(), "SessaoInexistente");
    }

    [Fact]
    public async Task SessaoDeOutroStaff_Recusa()
    {
        var (login, _) = Logado();
        await Recusado(login.Id, "bot-web", Suporte(Guid.CreateVersion7()).Id, "OutroStaff");
    }

    [Fact]
    public async Task SessaoEncerradaOuExpirada_Recusa()
    {
        var (login, staff) = Logado();
        var encerrada = Suporte(staff.Id);
        encerrada.Encerrar(staff.Id, "Ana", MotivoEncerramentoSuporte.Manual, _agora);
        await Recusado(login.Id, "bot-web", encerrada.Id, "SessaoInativa");

        var curta = Suporte(staff.Id, minutos: 15);
        _relogio.Advance(TimeSpan.FromMinutes(15));
        login.RegistrarAtividade(_relogio.GetUtcNow());
        await Recusado(login.Id, "bot-web", curta.Id, "SessaoInativa");
    }

    [Fact]
    public async Task ProdutoDiferente_Recusa()
    {
        var (login, staff) = Logado();
        await Recusado(login.Id, "crm-web", Suporte(staff.Id, "TARSYSBOT").Id, "ProdutoDiferente");
    }

    [Fact]
    public async Task EmpresaClienteDesativada_Recusa()
    {
        var (login, staff) = Logado();
        _gestao.ObterEmpresaAsync(_cliente, Arg.Any<CancellationToken>()).Returns(new EmpresaConsulta(_cliente, "PILOTO", "Piloto", false));
        await Recusado(login.Id, "bot-web", Suporte(staff.Id).Id, "EmpresaInativa");
    }

    [Fact]
    public async Task SemLicencaNaoCancelada_Recusa()
    {
        var (login, staff) = Logado();
        _gestao.LicencaNaoCanceladaAsync(_cliente, "TARSYSBOT", Arg.Any<CancellationToken>()).Returns((LicencaConsulta?)null);
        await Recusado(login.Id, "bot-web", Suporte(staff.Id).Id, "SemLicenca");
    }
}

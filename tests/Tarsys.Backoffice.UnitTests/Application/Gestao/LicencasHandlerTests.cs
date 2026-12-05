using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Features.Licencas;
using Tarsys.Backoffice.Application.Gestao.Licencas;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.UnitTests.Application.Gestao;

/// <summary>US2: casos de uso de licença.</summary>
public sealed class LicencasHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly ILicencaRepositorio _repositorio = Substitute.For<ILicencaRepositorio>();
    private readonly FakeTimeProvider _relogio = new(_agora);
    private readonly IOutbox _outbox = Substitute.For<IOutbox>();
    private readonly IProdutosDaEmpresa _produtos = Substitute.For<IProdutosDaEmpresa>();

    private AvisosProdutos Avisos => new(_outbox, _produtos, _relogio);

    private RegistrarLicencaHandler Registrar => new(_repositorio, Avisos, _relogio);

    private static Empresa NovaEmpresa() =>
        Empresa.Criar(new DadosEmpresa { Codigo = "exemplo", Nome = "Depósito Exemplo", Unidades = ["Loja Centro"] }, _agora).Value;

    private static RegistrarLicencaCommand Comando(string produto = ProdutoTarsys.Crm) =>
        new(Guid.CreateVersion7(), produto, "Piloto", "Trial", _agora, _agora.AddDays(60));

    [Fact]
    public async Task Registrar_EmpresaInexistente_NaoEncontrado()
    {
        _repositorio.ObterEmpresaAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Empresa?)null);

        var resultado = await Registrar.Handle(Comando(), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
        _repositorio.DidNotReceive().Adicionar(Arg.Any<Licenca>());
    }

    [Fact]
    public async Task Registrar_EmpresaDesativada_RegraNegocioSemEvento()
    {
        var empresa = NovaEmpresa();
        empresa.Desativar();
        _repositorio.ObterEmpresaAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(empresa);

        var resultado = await Registrar.Handle(Comando(), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        _repositorio.DidNotReceive().Adicionar(Arg.Any<Licenca>());
        _outbox.DidNotReceive().Gravar(Arg.Any<EventoIntegracao>());
    }

    [Fact]
    public async Task Registrar_Backoffice_RegraNegocio()
    {
        _repositorio.ObterEmpresaAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(NovaEmpresa());
        _repositorio.ObterProdutoAsync(ProdutoTarsys.Backoffice, Arg.Any<CancellationToken>())
            .Returns(new ProdutoTarsys(ProdutoTarsys.Backoffice, "Backoffice", licenciavel: false));

        var resultado = await Registrar.Handle(Comando(ProdutoTarsys.Backoffice), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        _repositorio.DidNotReceive().Adicionar(Arg.Any<Licenca>());
        _outbox.DidNotReceive().Gravar(Arg.Any<EventoIntegracao>());
    }

    [Fact]
    public async Task Registrar_ProdutoDesconhecido_Validacao()
    {
        _repositorio.ObterEmpresaAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(NovaEmpresa());

        var resultado = await Registrar.Handle(Comando("XYZ"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
    }

    [Fact]
    public async Task Registrar_Valida_AdicionaEDevolveOId()
    {
        var comando = Comando();
        _repositorio.ObterEmpresaAsync(comando.EmpresaId, Arg.Any<CancellationToken>()).Returns(NovaEmpresa());
        _repositorio.ObterProdutoAsync(ProdutoTarsys.Crm, Arg.Any<CancellationToken>())
            .Returns(new ProdutoTarsys(ProdutoTarsys.Crm, "Tarsys CRM", licenciavel: true));

        var resultado = await Registrar.Handle(comando, CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        _repositorio.Received(1).Adicionar(Arg.Is<Licenca>(l =>
            l.Id == resultado.Value && l.EmpresaId == comando.EmpresaId && l.Status == StatusLicenca.Trial));
        _outbox.Received(1).Gravar(Arg.Is<EventoIntegracao>(e =>
            e.EventType == EventosProdutos.TenantProvisionado && e.Versao == 2 && e.Destino == ProdutoTarsys.Crm));
    }

    [Fact]
    public async Task Editar_LicencaInexistente_NaoEncontrado()
    {
        var resultado = await new EditarLicencaHandler(_repositorio, Avisos, _relogio)
            .Handle(new EditarLicencaCommand(Guid.CreateVersion7(), "Piloto", null, "1"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
    }

    [Fact]
    public async Task Editar_ConfereAVersaoLidaPeloCliente()
    {
        var licenca = Licenca.Registrar(Guid.CreateVersion7(),
            new ProdutoTarsys(ProdutoTarsys.Crm, "Tarsys CRM", licenciavel: true), "Piloto", StatusLicenca.Trial, _agora, null, _agora).Value;
        _repositorio.ObterAsync(licenca.Id, Arg.Any<CancellationToken>()).Returns(licenca);

        var resultado = await new EditarLicencaHandler(_repositorio, Avisos, _relogio)
            .Handle(new EditarLicencaCommand(licenca.Id, "Piloto 2", _agora.AddDays(30), "4242"), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        _repositorio.Received(1).DefinirVersaoEsperada(licenca, 4242u);
        licenca.Plano.Should().Be("Piloto 2");
        _outbox.Received(1).Gravar(Arg.Is<EventoIntegracao>(e =>
            e.EventType == EventosProdutos.ConfiguracaoTenantAlterada && e.Destino == ProdutoTarsys.Crm && e.EmpresaId == licenca.EmpresaId));
    }

    [Fact]
    public async Task MudarStatus_LicencaInexistente_NaoEncontrado()
    {
        var resultado = await new MudarStatusLicencaHandler(_repositorio, Avisos, _relogio)
            .Handle(new MudarStatusLicencaCommand(Guid.CreateVersion7(), "cancelar"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
        _outbox.DidNotReceive().Gravar(Arg.Any<EventoIntegracao>());
    }

    [Fact]
    public async Task MudarStatus_Cancelar_AvisaSoOProdutoDaLicenca_TransicaoRecusadaNaoAvisa()
    {
        var licenca = Licenca.Registrar(Guid.CreateVersion7(),
            new ProdutoTarsys(ProdutoTarsys.TarsysBot, "TarsysBot", licenciavel: true), "Piloto", StatusLicenca.Trial, _agora, null, _agora).Value;
        _repositorio.ObterAsync(licenca.Id, Arg.Any<CancellationToken>()).Returns(licenca);
        var handler = new MudarStatusLicencaHandler(_repositorio, Avisos, _relogio);

        (await handler.Handle(new MudarStatusLicencaCommand(licenca.Id, "reativar"), CancellationToken.None)).IsSuccess.Should().BeFalse();
        _outbox.DidNotReceive().Gravar(Arg.Any<EventoIntegracao>());

        (await handler.Handle(new MudarStatusLicencaCommand(licenca.Id, "cancelar"), CancellationToken.None)).IsSuccess.Should().BeTrue();
        _outbox.Received(1).Gravar(Arg.Is<EventoIntegracao>(e =>
            e.EventType == EventosProdutos.ConfiguracaoTenantAlterada && e.Destino == ProdutoTarsys.TarsysBot));
    }

    [Fact]
    public void Validators_RecusamEntradasForaDoContrato()
    {
        new RegistrarLicencaValidator().Validate(new RegistrarLicencaCommand(Guid.Empty, "", "", "Suspensa", _agora, _agora.AddDays(-1)))
            .Errors.Select(e => e.PropertyName).Should().Contain(["Produto", "Plano", "Status", "ValidaAte"]);
        new EditarLicencaValidator().Validate(new EditarLicencaCommand(Guid.CreateVersion7(), "", null, "abc"))
            .Errors.Select(e => e.PropertyName).Should().Contain(["Plano", "Versao"]);
        new MudarStatusLicencaValidator().Validate(new MudarStatusLicencaCommand(Guid.CreateVersion7(), "apagar"))
            .Errors.Select(e => e.PropertyName).Should().Contain("Acao");
    }
}

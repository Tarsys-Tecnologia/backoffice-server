using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Licencas;
using Tarsys.Backoffice.Application.Gestao.Licencas;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.UnitTests.Application.Gestao;

/// <summary>T022 (spec 004, US2, FR-009): reenvio do provisionamento e as recusas.</summary>
public sealed class ReprovisionarProdutoHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly ProdutoTarsys _bot = new(ProdutoTarsys.TarsysBot, "TarsysBot", licenciavel: true, "BOT.");
    private readonly ILicencaRepositorio _repositorio = Substitute.For<ILicencaRepositorio>();
    private readonly IOutbox _outbox = Substitute.For<IOutbox>();
    private readonly IAuditoria _auditoria = Substitute.For<IAuditoria>();
    private readonly Empresa _empresa =
        Empresa.Criar(new DadosEmpresa { Codigo = "exemplo", Nome = "Depósito Exemplo", Unidades = ["Loja Centro"] }, _agora).Value;

    private ReprovisionarProdutoHandler Handler =>
        new(_repositorio, new AvisosProdutos(_outbox, Substitute.For<IProdutosDaEmpresa>(), new FakeTimeProvider(_agora), new CatalogoDeTeste()), _auditoria);

    private Licenca Licenca(StatusLicenca status = StatusLicenca.Trial) =>
        global::Tarsys.Backoffice.Domain.Gestao.Licencas.Licenca.Registrar(_empresa.Id, _bot, PlanosDeTeste.Piloto(_bot, _agora), status, _agora, null, null, _agora).Value;

    private Task<Result<Guid>> ReprovisionarAsync() =>
        Handler.Handle(new ReprovisionarProdutoCommand(_empresa.Id, ProdutoTarsys.TarsysBot), CancellationToken.None);

    [Fact]
    public async Task ComLicencaTrial_GravaOEventoEAuditaComOEventId()
    {
        var eventId = Guid.CreateVersion7();
        var licenca = Licenca();
        _repositorio.ObterEmpresaAsync(_empresa.Id, Arg.Any<CancellationToken>()).Returns(_empresa);
        _repositorio.ObterVigenteAsync(_empresa.Id, ProdutoTarsys.TarsysBot, Arg.Any<CancellationToken>()).Returns(licenca);
        _outbox.Gravar(Arg.Any<EventoIntegracao>()).Returns(eventId);

        var resultado = await ReprovisionarAsync();

        resultado.Value.Should().Be(eventId);
        _auditoria.Received(1).Registrar("Gestao.Licenca", licenca.Id.ToString(), "Reprovisionar", Arg.Any<object?>(), _empresa.Id);
    }

    [Fact]
    public async Task EmpresaInexistente_NaoEncontrado()
    {
        (await ReprovisionarAsync()).Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
        _outbox.DidNotReceive().Gravar(Arg.Any<EventoIntegracao>());
    }

    [Fact]
    public async Task EmpresaDesativada_RegraNegocio()
    {
        _empresa.Desativar();
        _repositorio.ObterEmpresaAsync(_empresa.Id, Arg.Any<CancellationToken>()).Returns(_empresa);
        _repositorio.ObterVigenteAsync(_empresa.Id, ProdutoTarsys.TarsysBot, Arg.Any<CancellationToken>()).Returns(Licenca());

        (await ReprovisionarAsync()).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        _outbox.DidNotReceive().Gravar(Arg.Any<EventoIntegracao>());
        _auditoria.DidNotReceiveWithAnyArgs().Registrar(default!, default!, default!, default);
    }

    [Fact]
    public async Task SemLicencaOuSuspensa_RegraNegocio()
    {
        _repositorio.ObterEmpresaAsync(_empresa.Id, Arg.Any<CancellationToken>()).Returns(_empresa);
        var suspensa = Licenca();
        suspensa.Aplicar(AcaoLicenca.Suspender, _agora);

        foreach (var vigente in new[] { null, suspensa })
        {
            _repositorio.ObterVigenteAsync(_empresa.Id, ProdutoTarsys.TarsysBot, Arg.Any<CancellationToken>()).Returns(vigente);

            (await ReprovisionarAsync()).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        }

        _outbox.DidNotReceive().Gravar(Arg.Any<EventoIntegracao>());
    }

    [Theory]
    [InlineData("CRM", true)]
    [InlineData("TARSYSBOT", true)]
    [InlineData("BACKOFFICE", false)]
    [InlineData("xpto", false)]
    public async Task Validator_SoProdutosDeCliente(string produto, bool valido) =>
        (await new ReprovisionarProdutoValidator(new CatalogoDeTeste()).ValidateAsync(new ReprovisionarProdutoCommand(Guid.CreateVersion7(), produto), TestContext.Current.CancellationToken)).IsValid.Should().Be(valido);
}

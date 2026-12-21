using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Features.Parametros.DefinirValorParametro;
using Tarsys.Backoffice.Application.Gestao.Parametros;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Parametros;

namespace Tarsys.Backoffice.UnitTests.Application;

/// <summary>Caso de uso DefinirValorParametro (FR-019, FR-020, cenário US3-4).</summary>
public sealed class DefinirValorParametroHandlerTests
{
    private readonly IParametroRepositorio _repositorio = Substitute.For<IParametroRepositorio>();
    private readonly FakeTimeProvider _relogio = new(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
    private readonly ParametroDefinicao _definicao = ParametroDefinicao.Criar(
        Guid.NewGuid(), "auth.bloqueio.tentativas", TipoParametro.Int, "5", "BACKOFFICE.AUTH",
        [EscopoParametro.Sistema, EscopoParametro.Empresa], "Tentativas até bloquear", 3, 10, somenteStaff: true);

    private readonly IOutbox _outbox = Substitute.For<IOutbox>();
    private readonly IProdutosDaEmpresa _produtos = Substitute.For<IProdutosDaEmpresa>();

    public DefinirValorParametroHandlerTests()
    {
        _produtos.LicenciadosAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([ProdutoTarsys.Crm]);
        _repositorio.EmpresaExisteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private DefinirValorParametroHandler Handler() => new(_repositorio, new AvisosProdutos(_outbox, _produtos, _relogio, new UnitTests.Application.Gestao.CatalogoDeTeste()), _relogio);

    private static ParametroDefinicao DefinicaoDe(string modulo) => ParametroDefinicao.Criar(
        Guid.NewGuid(), "crm.funil.etapas", TipoParametro.Int, "5", modulo,
        [EscopoParametro.Sistema, EscopoParametro.Empresa], "Etapas do funil", 1, 20, somenteStaff: false);

    [Theory]
    [InlineData("CRM.FUNIL", 1)]
    [InlineData("BOT.FLUXOS", 0)]
    public async Task Handle_ParametroDeModuloDeProduto_AvisaSoSeOProdutoTemLicenca(string modulo, int eventos)
    {
        var empresa = Guid.NewGuid();
        var definicao = DefinicaoDe(modulo);
        _repositorio.ObterDefinicaoAsync("crm.funil.etapas", Arg.Any<CancellationToken>()).Returns(definicao);

        var resultado = await Handler().Handle(new DefinirValorParametroCommand("crm.funil.etapas", empresa, "7"), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        _outbox.Received(eventos).Gravar(Arg.Is<EventoIntegracao>(e =>
            e.EventType == EventosProdutos.ConfiguracaoTenantAlterada && e.EmpresaId == empresa && e.Destino == ProdutoTarsys.Crm));
    }

    [Fact]
    public async Task Handle_ValorForaDaFaixa_RetornaParametroForaDaFaixaSemGravar()
    {
        _repositorio.ObterDefinicaoAsync("auth.bloqueio.tentativas", Arg.Any<CancellationToken>()).Returns(_definicao);

        var resultado = await Handler().Handle(new DefinirValorParametroCommand("auth.bloqueio.tentativas", Guid.NewGuid(), "11"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.ParametroForaDaFaixa);
        _repositorio.DidNotReceive().Adicionar(Arg.Any<ParametroValor>());
    }

    [Fact]
    public async Task Handle_ChaveInexistente_RetornaNaoEncontrado()
    {
        _repositorio.ObterDefinicaoAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((ParametroDefinicao?)null);

        var resultado = await Handler().Handle(new DefinirValorParametroCommand("auth.nao.existe", Guid.NewGuid(), "1"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
    }

    [Fact]
    public async Task Handle_PrimeiroValorDaEmpresa_AdicionaComOValorEAData()
    {
        var empresa = Guid.NewGuid();
        _repositorio.ObterDefinicaoAsync("auth.bloqueio.tentativas", Arg.Any<CancellationToken>()).Returns(_definicao);
        _repositorio.ObterValorEmpresaAsync(_definicao.Id, empresa, Arg.Any<CancellationToken>()).Returns((ParametroValor?)null);

        var resultado = await Handler().Handle(new DefinirValorParametroCommand("auth.bloqueio.tentativas", empresa, "7"), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        _repositorio.Received(1).Adicionar(Arg.Is<ParametroValor>(v =>
            v.EscopoId == empresa && v.Valor == "7" && v.Escopo == EscopoParametro.Empresa && v.AlteradoEm == _relogio.GetUtcNow()));
    }

    [Fact]
    public async Task Handle_EmpresaJaTemValor_AlteraOExistenteSemAdicionar()
    {
        var empresa = Guid.NewGuid();
        var existente = ParametroValor.Criar(_definicao, EscopoParametro.Empresa, empresa, "4", _relogio.GetUtcNow()).Value;
        _repositorio.ObterDefinicaoAsync("auth.bloqueio.tentativas", Arg.Any<CancellationToken>()).Returns(_definicao);
        _repositorio.ObterValorEmpresaAsync(_definicao.Id, empresa, Arg.Any<CancellationToken>()).Returns(existente);

        var resultado = await Handler().Handle(new DefinirValorParametroCommand("auth.bloqueio.tentativas", empresa, "8"), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        existente.Valor.Should().Be("8");
        _repositorio.DidNotReceive().Adicionar(Arg.Any<ParametroValor>());
    }

    [Fact]
    public void Validator_ChaveOuEmpresaVazias_Invalido()
    {
        var resultado = new DefinirValorParametroValidator().Validate(new DefinirValorParametroCommand("", Guid.Empty, ""));

        resultado.Errors.Select(e => e.PropertyName).Should().Contain(["Chave", "EmpresaId", "Valor"]);
    }
}

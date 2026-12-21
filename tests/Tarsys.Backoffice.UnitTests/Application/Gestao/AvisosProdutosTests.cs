using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.UnitTests.Application.Gestao;

/// <summary>
/// T007 (spec 004, research R2): quem recebe <c>ConfiguracaoTenantAlterada</c> e como nasce o <c>TenantProvisionado</c>
/// v2 (data-model "Regras de quem recebe").
/// </summary>
public sealed class AvisosProdutosTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly ProdutoTarsys _crm = new(ProdutoTarsys.Crm, "CRM", licenciavel: true, "CRM.");
    private readonly IOutbox _outbox = Substitute.For<IOutbox>();
    private readonly IProdutosDaEmpresa _produtos = Substitute.For<IProdutosDaEmpresa>();
    private readonly List<EventoIntegracao> _gravados = [];

    public AvisosProdutosTests() =>
        _outbox.Gravar(Arg.Do<EventoIntegracao>(_gravados.Add)).Returns(_ => Guid.CreateVersion7());

    private AvisosProdutos Avisos => new(_outbox, _produtos, new FakeTimeProvider(_agora), new CatalogoDeTeste());

    [Fact]
    public async Task ConfiguracaoAlterada_DaEmpresa_UmEventoPorProdutoComLicencaNaoCancelada()
    {
        var empresaId = Guid.CreateVersion7();
        _produtos.LicenciadosAsync(empresaId, Arg.Any<CancellationToken>()).Returns([ProdutoTarsys.Crm, ProdutoTarsys.TarsysBot]);

        await Avisos.ConfiguracaoAlteradaAsync(empresaId, CancellationToken.None);

        _gravados.Should().HaveCount(2).And.AllSatisfy(e =>
        {
            e.EventType.Should().Be(EventosProdutos.ConfiguracaoTenantAlterada);
            e.Versao.Should().Be(1);
            e.EmpresaId.Should().Be(empresaId);
        });
        _gravados.Select(e => e.Destino).Should().BeEquivalentTo([ProdutoTarsys.Crm, ProdutoTarsys.TarsysBot]);
        _gravados.Select(e => e.Dados).Should().BeEquivalentTo([
            new DadosConfiguracaoAlterada(ProdutoTarsys.Crm, _agora),
            new DadosConfiguracaoAlterada(ProdutoTarsys.TarsysBot, _agora),
        ]);
    }

    [Fact]
    public async Task ConfiguracaoAlterada_EmpresaSemLicenca_NenhumEvento()
    {
        _produtos.LicenciadosAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);

        await Avisos.ConfiguracaoAlteradaAsync(Guid.CreateVersion7(), CancellationToken.None);

        _gravados.Should().BeEmpty();
    }

    [Fact]
    public void ConfiguracaoAlterada_DeUmProduto_SoParaEle()
    {
        var empresaId = Guid.CreateVersion7();

        Avisos.ConfiguracaoAlterada(empresaId, ProdutoTarsys.TarsysBot);

        _gravados.Should().ContainSingle().Which.Destino.Should().Be(ProdutoTarsys.TarsysBot);
        _produtos.ReceivedCalls().Should().BeEmpty("o produto já é conhecido");
    }

    [Fact]
    public async Task Provisionar_MontaAV2ComEmpresaLicencaModulosEUnidades_ParaOProdutoDaLicenca()
    {
        var empresa = Empresa.Criar(new DadosEmpresa
        {
            Codigo = "tropigas",
            Nome = "Tropigás",
            FusoHorario = "America/Araguaina",
            Unidades = ["Loja Centro", "Loja Norte"],
        }, _agora).Value;
        empresa.DesativarUnidade(empresa.Unidades[1].Id);
        var licenca = Licenca.Registrar(empresa.Id, _crm, PlanosDeTeste.Piloto(_crm, _agora),
            StatusLicenca.Trial, _agora, _agora.AddDays(60), null, _agora).Value;
        _produtos.ModulosEfetivosAsync(empresa.Id, licenca.PlanoId, ProdutoTarsys.Crm, Arg.Any<CancellationToken>()).Returns(["CRM.CORE", "CRM.FUNIL"]);

        var eventId = await Avisos.ProvisionarAsync(empresa, licenca, CancellationToken.None);

        eventId.Should().NotBeEmpty();
        var evento = _gravados.Should().ContainSingle().Subject;
        evento.EventType.Should().Be(EventosProdutos.TenantProvisionado);
        evento.Versao.Should().Be(2);
        evento.Destino.Should().Be(ProdutoTarsys.Crm);
        evento.EmpresaId.Should().Be(empresa.Id);
        evento.Dados.Should().BeEquivalentTo(new DadosTenantProvisionado(
            new EmpresaEvento("TROPIGAS", "Tropigás", "America/Araguaina"),
            new LicencaEvento(ProdutoTarsys.Crm, "PILOTO", "Trial", _agora, _agora.AddDays(60)),
            ["CRM.CORE", "CRM.FUNIL"],
            [new UnidadeEvento(empresa.Unidades[0].Id, "Loja Centro", true), new UnidadeEvento(empresa.Unidades[1].Id, "Loja Norte", false)]));
    }
}

using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Empresas;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.MudarSituacaoEmpresa;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.UnitTests.Application.Gestao;

/// <summary>Spec 004, US5: desativar e reativar a empresa.</summary>
public sealed class MudarSituacaoEmpresaHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private readonly IEmpresaRepositorio _repositorio = Substitute.For<IEmpresaRepositorio>();
    private readonly ISessoesDaEmpresa _sessoes = Substitute.For<ISessoesDaEmpresa>();
    private readonly IOutbox _outbox = Substitute.For<IOutbox>();
    private readonly IProdutosDaEmpresa _produtos = Substitute.For<IProdutosDaEmpresa>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    public MudarSituacaoEmpresaHandlerTests() =>
        _produtos.LicenciadosAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([ProdutoTarsys.Crm, ProdutoTarsys.TarsysBot]);

    private MudarSituacaoEmpresaHandler Handler => new(_repositorio, _sessoes, new AvisosProdutos(_outbox, _produtos, _relogio, new CatalogoDeTeste()));

    private Empresa Existente()
    {
        var empresa = Empresa.Criar(new DadosEmpresa { Codigo = "exemplo", Nome = "Exemplo", Unidades = ["Matriz"] }, _agora).Value;
        _repositorio.ObterAsync(empresa.Id, Arg.Any<CancellationToken>()).Returns(empresa);
        return empresa;
    }

    private async Task NenhumEfeitoAsync()
    {
        await _sessoes.DidNotReceive().RevogarTodasAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _outbox.DidNotReceive().Gravar(Arg.Any<EventoIntegracao>());
    }

    [Fact]
    public async Task Desativar_RevogaAsSessoesEAvisaCadaProduto_SemAcessoRevogado()
    {
        var empresa = Existente();

        var resultado = await Handler.Handle(new MudarSituacaoEmpresaCommand(empresa.Id, AcaoEmpresa.Desativar), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        empresa.Status.Should().Be(StatusEmpresa.Desativada);
        await _sessoes.Received(1).RevogarTodasAsync(empresa.Id, Arg.Any<CancellationToken>());
        _outbox.Received(2).Gravar(Arg.Is<EventoIntegracao>(e => e.EventType == EventosProdutos.ConfiguracaoTenantAlterada && e.EmpresaId == empresa.Id));
        _outbox.DidNotReceive().Gravar(Arg.Is<EventoIntegracao>(e => e.EventType != EventosProdutos.ConfiguracaoTenantAlterada));
    }

    [Fact]
    public async Task Reativar_AvisaOsProdutosSemMexerNasSessoes()
    {
        var empresa = Existente();
        empresa.Desativar();

        var resultado = await Handler.Handle(new MudarSituacaoEmpresaCommand(empresa.Id, AcaoEmpresa.Reativar), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        empresa.Status.Should().Be(StatusEmpresa.Ativa);
        await _sessoes.DidNotReceive().RevogarTodasAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _outbox.Received(2).Gravar(Arg.Any<EventoIntegracao>());
    }

    [Fact]
    public async Task JaNaSituacaoPedida_RegraNegocioSemEfeito()
    {
        var empresa = Existente();

        var resultado = await Handler.Handle(new MudarSituacaoEmpresaCommand(empresa.Id, AcaoEmpresa.Reativar), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        await NenhumEfeitoAsync();
    }

    [Fact]
    public async Task EmpresaTarsys_NaoDesativa()
    {
        var resultado = await Handler.Handle(new MudarSituacaoEmpresaCommand(IGestaoConsulta.IdEmpresaTarsys, AcaoEmpresa.Desativar), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        await NenhumEfeitoAsync();
    }

    [Fact]
    public async Task Inexistente_NaoEncontrado()
    {
        var resultado = await Handler.Handle(new MudarSituacaoEmpresaCommand(Guid.CreateVersion7(), AcaoEmpresa.Desativar), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
        await NenhumEfeitoAsync();
    }
}

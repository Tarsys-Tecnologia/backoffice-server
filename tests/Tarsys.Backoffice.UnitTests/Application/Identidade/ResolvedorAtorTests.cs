using AwesomeAssertions;
using NSubstitute;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>T004 (spec 005, FR-003, research R1): o ator do cliente vem do acesso no banco, a cada pedido.</summary>
public sealed class ResolvedorAtorTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid _empresa = Guid.CreateVersion7();
    private static readonly Guid _a1 = Guid.CreateVersion7();
    private static readonly Guid _a2 = Guid.CreateVersion7();

    private readonly IAcessoRepositorio _acessos = Substitute.For<IAcessoRepositorio>();
    private readonly IGestaoConsulta _gestao = Substitute.For<IGestaoConsulta>();

    public ResolvedorAtorTests() => _gestao.UnidadesAtivasAsync(_empresa, Arg.Any<CancellationToken>()).Returns([_a1]);

    private ResolvedorAtor Resolvedor => new(_acessos, _gestao);

    private Acesso Guardar(Cargo cargo, Guid? empresa = null, bool ativo = true, Guid[]? unidades = null)
    {
        var pessoa = Pessoa.Criar("Ana", "ana@exemplo.test", false, _agora).Value;
        var acesso = Acesso.Criar(pessoa, empresa ?? _empresa, Usuario.Criar("ana").Value, cargo, unidades ?? [_a1, _a2], ["CRM"], ["CRM", "TARSYSBOT"], _agora).Value;
        if (ativo)
        {
            acesso.Ativar(_agora);
        }

        _acessos.ObterAsync(acesso.Id, Arg.Any<CancellationToken>()).Returns((acesso, pessoa));
        return acesso;
    }

    [Fact]
    public async Task Staff_EhStaffSemLerOBanco()
    {
        (await Resolvedor.ResolverAsync(_empresa, Solicitante.Staff, CancellationToken.None)).Value.Should().Be(AtorAcessos.Staff);
        await _acessos.DidNotReceive().ObterAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Administrador_Ativo_DaEmpresa()
    {
        var acesso = Guardar(Cargo.Administrador);

        (await Resolvedor.ResolverAsync(_empresa, Solicitante.Cliente(acesso.Id), CancellationToken.None)).Value
            .Should().Be(new AtorAcessos.Administrador(acesso.Id));
    }

    [Fact]
    public async Task Gerente_FicaSoComAsUnidadesAtivas()
    {
        var acesso = Guardar(Cargo.Gerente);

        var ator = (await Resolvedor.ResolverAsync(_empresa, Solicitante.Cliente(acesso.Id), CancellationToken.None)).Value;

        ator.Should().BeOfType<AtorAcessos.Gerente>().Which.Unidades.Should().Equal(_a1);
    }

    [Fact]
    public async Task Inexistente_Proibido() =>
        (await Resolvedor.ResolverAsync(_empresa, Solicitante.Cliente(Guid.CreateVersion7()), CancellationToken.None)).Error!.Code
            .Should().Be(Error.Codigos.Proibido);

    [Fact]
    public async Task DeOutraEmpresa_Proibido()
    {
        var acesso = Guardar(Cargo.Administrador, empresa: Guid.CreateVersion7());

        (await Resolvedor.ResolverAsync(_empresa, Solicitante.Cliente(acesso.Id), CancellationToken.None)).Error!.Code
            .Should().Be(Error.Codigos.Proibido);
    }

    [Fact]
    public async Task PendenteOuDesativado_Proibido()
    {
        var pendente = Guardar(Cargo.Administrador, ativo: false);
        var desativado = Guardar(Cargo.Gerente);
        desativado.Desativar(_agora);

        (await Resolvedor.ResolverAsync(_empresa, Solicitante.Cliente(pendente.Id), CancellationToken.None)).Error!.Code
            .Should().Be(Error.Codigos.Proibido);
        (await Resolvedor.ResolverAsync(_empresa, Solicitante.Cliente(desativado.Id), CancellationToken.None)).Error!.Code
            .Should().Be(Error.Codigos.Proibido);
    }

    [Fact]
    public async Task Colaborador_Proibido()
    {
        var acesso = Guardar(Cargo.Colaborador, unidades: [_a1]);

        (await Resolvedor.ResolverAsync(_empresa, Solicitante.Cliente(acesso.Id), CancellationToken.None)).Error!.Code
            .Should().Be(Error.Codigos.Proibido);
    }
}

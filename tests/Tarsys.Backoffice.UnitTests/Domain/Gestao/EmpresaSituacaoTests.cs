using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>T004 (spec 004): desativar e reativar a empresa (FR-014) e o que a empresa desativada recusa (FR-015).</summary>
public sealed class EmpresaSituacaoTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static Empresa Criar() => Empresa.Criar(new DadosEmpresa
    {
        Codigo = "exemplo",
        Nome = "Depósito Exemplo",
        Unidades = ["Loja Centro"],
    }, _agora).Value;

    [Fact]
    public void Desativar_EmpresaAtiva_FicaDesativada()
    {
        var empresa = Criar();

        empresa.Desativar().Should().BeNull();

        empresa.Status.Should().Be(StatusEmpresa.Desativada);
    }

    [Fact]
    public void Desativar_JaDesativada_RegraNegocio()
    {
        var empresa = Criar();
        empresa.Desativar();

        empresa.Desativar()!.Code.Should().Be(Error.Codigos.RegraNegocio);
    }

    [Fact]
    public void Reativar_Desativada_VoltaAtivaComAsMesmasUnidades()
    {
        var empresa = Criar();
        empresa.Desativar();

        empresa.Reativar().Should().BeNull();

        empresa.Status.Should().Be(StatusEmpresa.Ativa);
        empresa.Unidades.Should().ContainSingle().Which.Ativa.Should().BeTrue();
    }

    [Fact]
    public void Reativar_JaAtiva_RegraNegocio() =>
        Criar().Reativar()!.Code.Should().Be(Error.Codigos.RegraNegocio);

    [Fact]
    public void IncluirUnidade_EmpresaDesativada_RegraNegocioESemUnidadeNova()
    {
        var empresa = Criar();
        empresa.Desativar();

        empresa.IncluirUnidade("Loja Norte", _agora).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);

        empresa.Unidades.Should().ContainSingle();
    }
}

using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>Agregado Empresa com unidades (data-model.md, US1, US3).</summary>
public sealed class EmpresaTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static Result<Empresa> Criar(params string[] unidades) => Empresa.Criar(new DadosEmpresa
    {
        Codigo = "exemplo",
        Nome = "Depósito Exemplo",
        FusoHorario = "America/Araguaina",
        Unidades = unidades,
    }, _agora);

    [Fact]
    public void Criar_ComUnidades_NasceAtivaComCodigoEmMaiusculasEUnidadesAtivas()
    {
        var empresa = Criar("Loja Centro", "Loja Norte").Value;

        empresa.Codigo.Should().Be("EXEMPLO");
        empresa.Status.Should().Be(StatusEmpresa.Ativa);
        empresa.CriadaEm.Should().Be(_agora);
        empresa.Unidades.Should().HaveCount(2).And.AllSatisfy(u =>
        {
            u.Ativa.Should().BeTrue();
            u.EmpresaId.Should().Be(empresa.Id);
        });
    }

    [Fact]
    public void Criar_SemUnidades_Validacao() =>
        Criar().Error!.Code.Should().Be(Error.Codigos.Validacao);

    [Fact]
    public void Criar_UnidadesComOMesmoNomeSemDiferenciarMaiusculas_Validacao() =>
        Criar("Loja Centro", "loja centro").Error!.Code.Should().Be(Error.Codigos.Validacao);

    [Fact]
    public void Criar_FusoPadrao_QuandoNaoInformado()
    {
        var empresa = Empresa.Criar(new DadosEmpresa { Codigo = "abc", Nome = "X", Unidades = ["Matriz"] }, _agora).Value;

        empresa.FusoHorario.Should().Be("America/Araguaina");
    }

    [Fact]
    public void Unidade_NomeNormalizado_EhOMinusculoSemEspacosNasPontas()
    {
        var empresa = Criar("  Loja CENTRO ").Value;

        empresa.Unidades.Single().Nome.Should().Be("Loja CENTRO");
        empresa.Unidades.Single().NomeNormalizado.Should().Be("loja centro");
    }

    [Fact]
    public void DesativarUnidade_UltimaAtiva_RegraNegocio()
    {
        var empresa = Criar("Matriz").Value;

        empresa.DesativarUnidade(empresa.Unidades.Single().Id)!.Code.Should().Be(Error.Codigos.RegraNegocio);
        empresa.Unidades.Single().Ativa.Should().BeTrue();
    }

    [Fact]
    public void RenomearUnidade_ParaNomeJaUsado_Conflito()
    {
        var empresa = Criar("Loja A", "Loja B").Value;
        var b = empresa.Unidades.Single(u => u.Nome == "Loja B");

        empresa.RenomearUnidade(b.Id, "LOJA A")!.Code.Should().Be(Error.Codigos.Conflito);
    }
}

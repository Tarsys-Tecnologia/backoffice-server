using AwesomeAssertions;
using Tarsys.Backoffice.Application.Comum.Auditoria;

namespace Tarsys.Backoffice.UnitTests.Application.Comum;

/// <summary>Spec 009: validação dos filtros da consulta de auditoria.</summary>
public sealed class ConsultaAuditoriaTests
{
    private static readonly ListarAuditoriaQuery Minima = new(null, null, null, null, null, null);

    private static bool Valida(ListarAuditoriaQuery q) => new ListarAuditoriaValidator().Validate(q).IsValid;

    [Fact]
    public void ConsultaMinima_EhValida() => Valida(Minima).Should().BeTrue();

    [Fact]
    public void AteAntesDeDe_Invalida()
    {
        var de = DateTimeOffset.UtcNow;
        Valida(Minima with { De = de, Ate = de.AddSeconds(-1) }).Should().BeFalse();
        Valida(Minima with { De = de, Ate = de }).Should().BeTrue();
    }

    [Fact]
    public void EntidadeIdSemEntidade_Invalida()
    {
        Valida(Minima with { EntidadeId = "x" }).Should().BeFalse();
        Valida(Minima with { Entidade = "Gestao.Empresa", EntidadeId = "x" }).Should().BeTrue();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Tamanho_FicaEntre1e100(int tamanho, bool valido) => Valida(Minima with { Tamanho = tamanho }).Should().Be(valido);

    [Fact]
    public void PaginaZero_Invalida() => Valida(Minima with { Pagina = 0 }).Should().BeFalse();
}

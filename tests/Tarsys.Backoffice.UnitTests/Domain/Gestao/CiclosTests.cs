using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>T004 (spec 008, research R3, FR-005, FR-015): datas do ciclo e da inadimplência.</summary>
public sealed class CiclosTests
{
    [Theory]
    [InlineData(10, "2026-12-05", "2026-12-10")]
    [InlineData(10, "2026-12-10", "2027-01-10")]
    [InlineData(31, "2027-02-01", "2027-02-28")]
    [InlineData(31, "2028-02-01", "2028-02-29")]
    [InlineData(30, "2027-02-28", "2027-03-30")]
    [InlineData(31, "2026-04-30", "2026-05-31")]
    public void Proximo_PrimeiroVencimentoDepoisDaData(int dia, string depoisDe, string esperado) =>
        Ciclos.Proximo(dia, DateOnly.Parse(depoisDe, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(DateOnly.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData(31, "2027-01-31", "2027-02-28")]
    [InlineData(31, "2027-02-28", "2027-03-31")]
    [InlineData(29, "2027-12-29", "2028-01-29")]
    [InlineData(29, "2028-01-29", "2028-02-29")]
    public void Seguinte_MesmoDiaNoMesSeguinte_UltimoDiaEmMesCurto(int dia, string vencimento, string esperado) =>
        Ciclos.Seguinte(dia, DateOnly.Parse(vencimento, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(DateOnly.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void DataGeracao_TiraAAntecedencia() =>
        Ciclos.DataGeracao(new DateOnly(2027, 1, 3), 5).Should().Be(new DateOnly(2026, 12, 29));

    [Fact]
    public void Hoje_NoFusoDaEmpresa_PertoDaMeiaNoiteUtc()
    {
        var agora = new DateTimeOffset(2026, 12, 11, 2, 30, 0, TimeSpan.Zero); // 23h30 do dia 10 em São Paulo

        Ciclos.Hoje(agora, "America/Sao_Paulo").Should().Be(new DateOnly(2026, 12, 10));
        Ciclos.Hoje(agora, "UTC").Should().Be(new DateOnly(2026, 12, 11));
    }

    [Fact]
    public void Inadimplencia_SuspendeNoDiaSeguinteAoFimDaTolerancia()
    {
        var vencimento = new DateOnly(2026, 12, 10);

        Inadimplencia.SuspensaoPrevistaEm(vencimento, 7).Should().Be(new DateOnly(2026, 12, 18));
        Inadimplencia.DeveSuspender(vencimento, new DateOnly(2026, 12, 17), 7).Should().BeFalse();
        Inadimplencia.DeveSuspender(vencimento, new DateOnly(2026, 12, 18), 7).Should().BeTrue();
        Inadimplencia.DeveSuspender(vencimento, new DateOnly(2026, 12, 11), 0).Should().BeTrue();
    }
}

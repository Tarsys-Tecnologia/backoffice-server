namespace Tarsys.Backoffice.Domain.Gestao.Cobranca;

/// <summary>
/// Datas do ciclo de cobrança (spec 008, research R3). Vencimento nos dias 29 a 31 cai no último dia dos meses curtos.
/// Todas as datas são do fuso da empresa.
/// </summary>
public static class Ciclos
{
    /// <summary>O vencimento de <paramref name="dia"/> no mês dado.</summary>
    public static DateOnly Vencimento(int dia, int ano, int mes) => new(ano, mes, Math.Min(dia, DateTime.DaysInMonth(ano, mes)));

    /// <summary>Primeiro vencimento estritamente depois de <paramref name="depoisDe"/>.</summary>
    public static DateOnly Proximo(int dia, DateOnly depoisDe)
    {
        var noMes = Vencimento(dia, depoisDe.Year, depoisDe.Month);
        if (noMes > depoisDe)
        {
            return noMes;
        }

        var seguinte = depoisDe.AddMonths(1);
        return Vencimento(dia, seguinte.Year, seguinte.Month);
    }

    /// <summary>O vencimento do mês seguinte ao de <paramref name="vencimento"/>, com o dia guardado na licença.</summary>
    public static DateOnly Seguinte(int dia, DateOnly vencimento)
    {
        var mes = new DateOnly(vencimento.Year, vencimento.Month, 1).AddMonths(1);
        return Vencimento(dia, mes.Year, mes.Month);
    }

    /// <summary>Dia em que a fatura do vencimento é gerada (<c>cobranca.antecedenciaDias</c>).</summary>
    public static DateOnly DataGeracao(DateOnly vencimento, int antecedencia) => vencimento.AddDays(-antecedencia);

    /// <summary>"Hoje" no fuso IANA da empresa.</summary>
    public static DateOnly Hoje(DateTimeOffset agora, string fuso)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fuso);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora, TimeZoneInfo.FindSystemTimeZoneById(fuso)).DateTime);
    }

    /// <summary>Meia-noite do dia no fuso IANA da empresa, como instante.</summary>
    public static DateTimeOffset InicioDoDia(DateOnly dia, string fuso)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fuso);
        var zona = TimeZoneInfo.FindSystemTimeZoneById(fuso);
        var local = dia.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zona.GetUtcOffset(local));
    }
}

/// <summary>Regra da suspensão por fatura vencida (spec 008, FR-015).</summary>
public static class Inadimplencia
{
    /// <summary>Primeiro dia em que a licença é suspensa: vencimento + tolerância + 1.</summary>
    public static DateOnly SuspensaoPrevistaEm(DateOnly vencimento, int tolerancia) => vencimento.AddDays(tolerancia + 1);

    public static bool DeveSuspender(DateOnly vencimento, DateOnly hoje, int tolerancia) => hoje >= SuspensaoPrevistaEm(vencimento, tolerancia);
}

using System.Globalization;

namespace Tarsys.Backoffice.Domain.Gestao.Cobranca;

/// <summary>Valores em centavos (BRL) escritos para pessoas: <c>R$ 149,90</c> e datas <c>dd/MM/aaaa</c>.</summary>
public static class Dinheiro
{
    private static readonly CultureInfo _ptBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Reais(long centavos) => (centavos / 100m).ToString("C", _ptBr);

    public static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}

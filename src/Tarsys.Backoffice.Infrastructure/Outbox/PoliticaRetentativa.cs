using System.Net;

namespace Tarsys.Backoffice.Infrastructure.Outbox;

public enum DesfechoEntrega
{
    Entregue,
    Repetir,
    Falhou,
}

/// <summary>
/// Política do transporte do CRM: 2xx entregue; 4xx (exceto 408 e 429) falha direto; 408, 429, 5xx, timeout ou rede
/// repetem com atrasos de 1 min, 5 min, 15 min, 1 h e 6 h. Esgotadas as 5 retentativas (6ª falha), o evento vira Falhou.
/// </summary>
public static class PoliticaRetentativa
{
    private static readonly TimeSpan[] _atrasos =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(6),
    ];

    /// <param name="status">Status da resposta; <c>null</c> = timeout ou erro de rede.</param>
    public static DesfechoEntrega Classificar(HttpStatusCode? status)
    {
        if (status is null)
        {
            return DesfechoEntrega.Repetir;
        }

        var codigo = (int)status.Value;
        return codigo switch
        {
            >= 200 and < 300 => DesfechoEntrega.Entregue,
            408 or 429 => DesfechoEntrega.Repetir,
            >= 400 and < 500 => DesfechoEntrega.Falhou,
            _ => DesfechoEntrega.Repetir,
        };
    }

    /// <summary>Atraso até a próxima tentativa depois da falha número <paramref name="falhas"/> (1 a 5).</summary>
    public static TimeSpan Atraso(int falhas) => _atrasos[Math.Clamp(falhas, 1, _atrasos.Length) - 1];

    public static bool Esgotou(int falhas) => falhas > _atrasos.Length;
}

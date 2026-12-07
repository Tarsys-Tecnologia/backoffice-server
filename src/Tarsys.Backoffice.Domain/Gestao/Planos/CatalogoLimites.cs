using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Gestao.Planos;

/// <summary>
/// Catálogo fixo dos limites de licença (spec 007, Q2, research R2). Limite novo = mudança de código e de contrato com
/// os produtos. Chave ausente = sem limite.
/// </summary>
public static class CatalogoLimites
{
    public const string MaxUsuarios = "MaxUsuarios";
    public const string MaxUnidades = "MaxUnidades";
    public const string MaxInstancias = "MaxInstancias";
    public const string MaxMensagensMes = "MaxMensagensMes";

    public static readonly IReadOnlyList<string> Chaves = [MaxInstancias, MaxMensagensMes, MaxUnidades, MaxUsuarios];

    /// <summary>Nulo se válido; senão <c>VALIDACAO</c> com <c>&lt;campo&gt;.&lt;chave&gt;</c>.</summary>
    public static Error? Validar(IReadOnlyDictionary<string, int>? limites, string campo)
    {
        if (limites is null)
        {
            return null;
        }

        var erros = new Dictionary<string, string[]>();
        foreach (var (chave, valor) in limites)
        {
            if (!Chaves.Contains(chave, StringComparer.Ordinal))
            {
                erros[$"{campo}.{chave}"] = [$"Limite desconhecido. Use {string.Join(", ", Chaves)}."];
            }
            else if (valor < 0)
            {
                erros[$"{campo}.{chave}"] = ["O limite não pode ser negativo."];
            }
        }

        return erros.Count == 0 ? null : Error.Validacao(erros);
    }

    /// <summary>Cópia ordenada (ordinal) do mapa, para gravar e comparar sem depender da ordem de chegada.</summary>
    public static SortedDictionary<string, int> Normalizar(IReadOnlyDictionary<string, int>? limites) =>
        new(limites?.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal) ?? [], StringComparer.Ordinal);

    /// <summary>Para cada chave: a sobrescrita, senão a do plano; ausente nos dois = sem chave. Ordem ordinal.</summary>
    public static IReadOnlyDictionary<string, int> Efetivos(IReadOnlyDictionary<string, int> doPlano, IReadOnlyDictionary<string, int> sobrescrita)
    {
        ArgumentNullException.ThrowIfNull(doPlano);
        ArgumentNullException.ThrowIfNull(sobrescrita);
        var efetivos = Normalizar(doPlano);
        foreach (var (chave, valor) in sobrescrita)
        {
            efetivos[chave] = valor;
        }

        return efetivos;
    }

    public static bool Iguais(IReadOnlyDictionary<string, int> a, IReadOnlyDictionary<string, int> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && v == p.Value);
}

/// <summary>Regra de vaga dos limites aplicados no Backoffice (spec 007, FR-019, FR-020).</summary>
public static class Vagas
{
    /// <summary>Cabe mais um? Sem limite, sempre.</summary>
    public static bool Cabe(int usadas, int? limite) => limite is not { } maximo || usadas + 1 <= maximo;
}

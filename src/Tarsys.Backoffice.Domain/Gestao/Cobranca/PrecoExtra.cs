using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Domain.Gestao.Cobranca;

public enum TipoExtra
{
    Limite,
    Modulo,
}

/// <summary>Item do catálogo de extras como chega do staff (spec 008, FR-002).</summary>
public sealed record ItemPrecoExtra(TipoExtra Tipo, string Item, long PrecoUnitario);

/// <summary>
/// Preço de um extra de um produto (tabela <c>gestao.PrecoExtra</c>, research R1): cada unidade acima do limite do plano
/// (<see cref="TipoExtra.Limite"/>, chave do <see cref="CatalogoLimites"/>) ou um módulo ligado por exceção
/// (<see cref="TipoExtra.Modulo"/>). Em centavos. Único por (produto, tipo, item).
/// </summary>
public sealed class PrecoExtra : Entity
{
    private PrecoExtra()
    {
    }

    public string Produto { get; private set; } = string.Empty;
    public TipoExtra Tipo { get; private set; }
    public string Item { get; private set; } = string.Empty;
    public long PrecoUnitario { get; private set; }
    public DateTimeOffset AlteradoEm { get; private set; }

    public ItemPrecoExtra ComoItem() => new(Tipo, Item, PrecoUnitario);

    internal static PrecoExtra Criar(string produto, ItemPrecoExtra item, DateTimeOffset agora) =>
        new() { Produto = produto, Tipo = item.Tipo, Item = item.Item, PrecoUnitario = item.PrecoUnitario, AlteradoEm = agora };
}

/// <summary>O catálogo de extras de um produto é trocado inteiro (research R1).</summary>
public static class PrecosExtras
{
    /// <summary>Valida e monta o catálogo novo; erros em <c>itens[i].item</c> e <c>itens[i].precoUnitario</c>.</summary>
    public static Result<IReadOnlyList<PrecoExtra>> Substituir(string produto, IReadOnlyList<ItemPrecoExtra> itens,
        IReadOnlyCollection<string> modulosDoProduto, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(produto);
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(modulosDoProduto);
        var erros = new Dictionary<string, string[]>();
        var vistos = new HashSet<(TipoExtra, string)>();
        for (var i = 0; i < itens.Count; i++)
        {
            var item = itens[i];
            var conhecido = item.Tipo switch
            {
                TipoExtra.Limite => CatalogoLimites.Chaves.Contains(item.Item, StringComparer.Ordinal),
                _ => modulosDoProduto.Contains(item.Item, StringComparer.Ordinal),
            };
            if (!conhecido)
            {
                erros[$"itens[{i}].item"] = [item.Tipo == TipoExtra.Limite
                    ? $"Limite desconhecido. Use {string.Join(", ", CatalogoLimites.Chaves)}."
                    : $"O módulo {item.Item} não é do {produto}."];
            }
            else if (!vistos.Add((item.Tipo, item.Item)))
            {
                erros[$"itens[{i}].item"] = ["Item repetido no catálogo."];
            }

            if (item.PrecoUnitario < 0)
            {
                erros[$"itens[{i}].precoUnitario"] = ["O preço não pode ser negativo."];
            }
        }

        if (erros.Count > 0)
        {
            return Error.Validacao(erros);
        }

        return Result<IReadOnlyList<PrecoExtra>>.Success([.. itens.Select(i => PrecoExtra.Criar(produto, i, agora))]);
    }

    /// <summary>Versão do conjunto (hash dos itens em ordem), para conflito na troca total. Catálogo vazio tem versão também.</summary>
    public static string Versao(IEnumerable<PrecoExtra> precos)
    {
        ArgumentNullException.ThrowIfNull(precos);
        var linhas = precos.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Tipo}|{p.Item}|{p.PrecoUnitario}"))
            .Order(StringComparer.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', linhas))))[..16];
    }
}

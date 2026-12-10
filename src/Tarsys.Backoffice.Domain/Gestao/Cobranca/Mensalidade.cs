using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Domain.Gestao.Cobranca;

public enum TipoItemFatura
{
    Plano,
    Extra,
}

/// <summary>Linha da mensalidade, em centavos.</summary>
public sealed record ItemMensalidade(TipoItemFatura Tipo, string Descricao, int Quantidade, long PrecoUnitario)
{
    public long Total => Quantidade * PrecoUnitario;
}

/// <summary>Algo que a prévia mostra ao staff e não vira cobrança (FR-004).</summary>
public sealed record AvisoMensalidade(string Codigo, string Item);

public sealed record ResultadoMensalidade(IReadOnlyList<ItemMensalidade> Itens, IReadOnlyList<AvisoMensalidade> Avisos, bool PlanoComPreco)
{
    public long Total => Itens.Sum(i => i.Total);

    /// <summary>Gera fatura: o plano tem preço e o total passa de zero.</summary>
    public bool Cobravel => PlanoComPreco && Total > 0;
}

/// <summary>
/// Mensalidade de uma licença (spec 008, FR-003, research R2): preço do plano + excedente de cada limite sobrescrito ×
/// preço do extra + módulos ligados por exceção. Sobrescrita abaixo do plano e exceção que desliga não dão desconto.
/// Função pura: a prévia do staff e a geração da fatura usam a mesma conta.
/// </summary>
public static class Mensalidade
{
    public const string PlanoSemPreco = "PlanoSemPreco";
    public const string ExtraSemPreco = "ExtraSemPreco";

    /// <summary>
    /// Sobrescrita "sem limite" sobre plano com limite (Q3). O modelo da 007 não representa esse caso (chave ausente na
    /// sobrescrita = vale o plano), então o aviso fica no contrato e não é gerado hoje.
    /// </summary>
    public const string ExtraIlimitado = "ExtraIlimitado";

    public static ResultadoMensalidade Calcular(Plano plano, IReadOnlyDictionary<string, int> sobrescrita,
        IReadOnlyCollection<string> ligadosPorExcecao, IReadOnlyCollection<ItemPrecoExtra> precos)
    {
        ArgumentNullException.ThrowIfNull(plano);
        ArgumentNullException.ThrowIfNull(sobrescrita);
        ArgumentNullException.ThrowIfNull(ligadosPorExcecao);
        ArgumentNullException.ThrowIfNull(precos);
        var itens = new List<ItemMensalidade>();
        var avisos = new List<AvisoMensalidade>();
        if (plano.PrecoMensal is { } precoPlano)
        {
            itens.Add(new ItemMensalidade(TipoItemFatura.Plano, $"Plano {plano.Codigo}", 1, precoPlano));
        }
        else
        {
            avisos.Add(new AvisoMensalidade(PlanoSemPreco, plano.Codigo));
        }

        foreach (var (chave, valor) in sobrescrita.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!plano.Limites.TryGetValue(chave, out var doPlano) || valor <= doPlano)
            {
                continue;
            }

            if (Preco(precos, TipoExtra.Limite, chave) is { } preco)
            {
                itens.Add(new ItemMensalidade(TipoItemFatura.Extra, $"Limite extra {chave}", valor - doPlano, preco));
            }
            else
            {
                avisos.Add(new AvisoMensalidade(ExtraSemPreco, chave));
            }
        }

        foreach (var modulo in ligadosPorExcecao.Except(plano.Modulos, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (Preco(precos, TipoExtra.Modulo, modulo) is { } preco)
            {
                itens.Add(new ItemMensalidade(TipoItemFatura.Extra, $"Módulo {modulo}", 1, preco));
            }
            else
            {
                avisos.Add(new AvisoMensalidade(ExtraSemPreco, modulo));
            }
        }

        return new ResultadoMensalidade(itens, avisos, plano.PrecoMensal is not null);
    }

    private static long? Preco(IEnumerable<ItemPrecoExtra> precos, TipoExtra tipo, string item) =>
        precos.FirstOrDefault(p => p.Tipo == tipo && p.Item == item)?.PrecoUnitario;
}

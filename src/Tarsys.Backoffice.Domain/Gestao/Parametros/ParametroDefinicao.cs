using System.Globalization;
using System.Text.Json;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Gestao.Parametros;

public enum TipoParametro
{
    Bool,
    Int,
    Decimal,
    String,
    Enum,
    Json,
}

public enum EscopoParametro
{
    Sistema,
    Plano,
    Empresa,
    Unidade,
}

/// <summary>
/// Definição de um parâmetro configurável (data-model.md). O <see cref="ValorPadrao"/> é o nível Sistema e
/// preserva o comportamento atual (Art. IV). Valores são JSON (coluna jsonb).
/// </summary>
public sealed class ParametroDefinicao : Entity
{
    private List<EscopoParametro> _escoposPermitidos = [];

    private ParametroDefinicao()
    {
    }

    public string Chave { get; private set; } = string.Empty;
    public TipoParametro Tipo { get; private set; }
    public string ValorPadrao { get; private set; } = string.Empty;
    public string Modulo { get; private set; } = string.Empty;
    public IReadOnlyList<EscopoParametro> EscoposPermitidos
    {
        get => _escoposPermitidos;
        private set => _escoposPermitidos = [.. value];
    }

    public string Descricao { get; private set; } = string.Empty;
    public decimal? Minimo { get; private set; }
    public decimal? Maximo { get; private set; }

    /// <summary>JSON com a lista de valores aceitos, só para <see cref="TipoParametro.Enum"/>.</summary>
    public string? ValoresPermitidos { get; private set; }

    public bool SomenteStaff { get; private set; }

    public static ParametroDefinicao Criar(
        Guid id, string chave, TipoParametro tipo, string valorPadrao, string modulo,
        IReadOnlyList<EscopoParametro> escoposPermitidos, string descricao, decimal? minimo, decimal? maximo,
        bool somenteStaff, string? valoresPermitidos = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(chave);
        ArgumentException.ThrowIfNullOrWhiteSpace(modulo);
        ArgumentNullException.ThrowIfNull(escoposPermitidos);
        if (escoposPermitidos.Count == 0)
        {
            throw new ArgumentException("Informe ao menos um escopo permitido.", nameof(escoposPermitidos));
        }

        var definicao = new ParametroDefinicao(id)
        {
            Chave = chave,
            Tipo = tipo,
            ValorPadrao = valorPadrao,
            Modulo = modulo,
            EscoposPermitidos = escoposPermitidos,
            Descricao = descricao,
            Minimo = minimo,
            Maximo = maximo,
            SomenteStaff = somenteStaff,
            ValoresPermitidos = valoresPermitidos,
        };

        if (definicao.ValidarValor(valorPadrao) is { } erro)
        {
            throw new ArgumentException($"Valor padrão inválido para {chave}: {erro.Message}", nameof(valorPadrao));
        }

        return definicao;
    }

    private ParametroDefinicao(Guid id) : base(id)
    {
    }

    public bool PermiteEscopo(EscopoParametro escopo) => _escoposPermitidos.Contains(escopo);

    /// <summary>
    /// Confere tipo e faixa de um valor JSON. Devolve <c>null</c> se válido; <c>VALIDACAO</c> se o tipo não confere;
    /// <c>PARAMETRO_FORA_DA_FAIXA</c> se o número está fora do mínimo/máximo ou o enum fora da lista.
    /// </summary>
    public Error? ValidarValor(string valorJson)
    {
        JsonElement valor;
        try
        {
            using var documento = JsonDocument.Parse(valorJson);
            valor = documento.RootElement.Clone();
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return ErroDeTipo();
        }

        return Tipo switch
        {
            TipoParametro.Bool => valor.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : ErroDeTipo(),
            TipoParametro.Int => valor.ValueKind == JsonValueKind.Number && valor.TryGetInt64(out var inteiro)
                ? Faixa(inteiro)
                : ErroDeTipo(),
            TipoParametro.Decimal => valor.ValueKind == JsonValueKind.Number && valor.TryGetDecimal(out var numero)
                ? Faixa(numero)
                : ErroDeTipo(),
            TipoParametro.String => valor.ValueKind == JsonValueKind.String ? null : ErroDeTipo(),
            TipoParametro.Enum => valor.ValueKind == JsonValueKind.String ? EnumPermitido(valor.GetString()!) : ErroDeTipo(),
            TipoParametro.Json => null,
            _ => ErroDeTipo(),
        };
    }

    private Error? Faixa(decimal numero)
    {
        if ((Minimo is { } minimo && numero < minimo) || (Maximo is { } maximo && numero > maximo))
        {
            return new Error(Error.Codigos.ParametroForaDaFaixa,
                string.Create(CultureInfo.InvariantCulture, $"{Chave} aceita valores de {Minimo} a {Maximo}."));
        }

        return null;
    }

    private Error? EnumPermitido(string valor)
    {
        var permitidos = ValoresPermitidos is null ? [] : JsonSerializer.Deserialize<string[]>(ValoresPermitidos) ?? [];
        return permitidos.Contains(valor, StringComparer.Ordinal)
            ? null
            : new Error(Error.Codigos.ParametroForaDaFaixa, $"{Chave} aceita: {string.Join(", ", permitidos)}.");
    }

    private Error ErroDeTipo() =>
        Error.Validacao(new Dictionary<string, string[]>
        {
            ["valor"] = [$"{Chave} espera um valor do tipo {Tipo.ToString().ToLowerInvariant()}."],
        });
}

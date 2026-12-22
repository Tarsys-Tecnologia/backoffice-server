using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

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
public sealed partial class ParametroDefinicao : Entity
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

    /// <summary>
    /// Definição de módulo de produto criada pelo staff (spec 007, FR-013, research R7). <c>prefixoProduto</c> é o prefixo do
    /// produto dono do módulo (<c>CRM.</c>); a chave começa com ele em minúsculas (<c>crm.</c>). Nulo = módulo que não é de
    /// produto. <c>Sistema</c> está sempre nos escopos; só o staff altera.
    /// </summary>
    public static Result<ParametroDefinicao> CriarDeProduto(string chave, TipoParametro tipo, string valorPadrao, string modulo,
        string? prefixoProduto, IReadOnlyList<EscopoParametro> escoposPermitidos, string descricao, decimal? minimo, decimal? maximo,
        string? valoresPermitidos)
    {
        ArgumentNullException.ThrowIfNull(escoposPermitidos);
        if (prefixoProduto is null)
        {
            return new Error(Error.Codigos.RegraNegocio, "Só os módulos dos produtos recebem definição pela API.");
        }

        var prefixo = prefixoProduto.ToLowerInvariant();

        var erros = new Dictionary<string, string[]>();
        if (chave is null || chave.Length > 150 || !PadraoChave().IsMatch(chave) || !chave.StartsWith(prefixo, StringComparison.Ordinal))
        {
            erros["chave"] = [$"A chave começa com {prefixo} e segue o padrão modulo.nome (letras e dígitos separados por ponto)."];
        }

        AcrescentarErros(erros, descricao, minimo, maximo, escoposPermitidos);
        if (erros.Count > 0)
        {
            return Error.Validacao(erros);
        }

        var definicao = new ParametroDefinicao(Guid.CreateVersion7())
        {
            Chave = chave!,
            Tipo = tipo,
            ValorPadrao = valorPadrao,
            Modulo = modulo!,
            EscoposPermitidos = escoposPermitidos,
            Descricao = descricao.Trim(),
            Minimo = minimo,
            Maximo = maximo,
            SomenteStaff = true,
            ValoresPermitidos = valoresPermitidos,
        };
        return definicao.ValidarValor(valorPadrao) is { } erro ? erro : Result<ParametroDefinicao>.Success(definicao);
    }

    /// <summary>
    /// Edita descrição, padrão, faixa, enum e escopos (chave, tipo e módulo são imutáveis). Com algum valor gravado fora da
    /// faixa ou do enum novos, ou num escopo retirado → <c>CONFLITO</c> com os escopos, sem mudar nada (FR-017).
    /// </summary>
    public Result<MudancaDefinicao> Editar(string descricao, string valorPadrao, decimal? minimo, decimal? maximo, string? valoresPermitidos,
        IReadOnlyList<EscopoParametro> escoposPermitidos, IReadOnlyCollection<ValorGravado> valores)
    {
        ArgumentNullException.ThrowIfNull(escoposPermitidos);
        ArgumentNullException.ThrowIfNull(valores);
        // Só o Backoffice é "da casa": os módulos de qualquer produto (inclusive os criados pela API) são editáveis.
        if (Modulo.StartsWith($"{ProdutoTarsys.Backoffice}.", StringComparison.Ordinal))
        {
            return new Error(Error.Codigos.RegraNegocio, $"{Chave} é do Backoffice e não muda pela API.");
        }

        var erros = new Dictionary<string, string[]>();
        AcrescentarErros(erros, descricao, minimo, maximo, escoposPermitidos);
        if (erros.Count > 0)
        {
            return Error.Validacao(erros);
        }

        var nova = new ParametroDefinicao(Id)
        {
            Chave = Chave,
            Tipo = Tipo,
            ValorPadrao = valorPadrao,
            Modulo = Modulo,
            EscoposPermitidos = escoposPermitidos,
            Descricao = descricao.Trim(),
            Minimo = minimo,
            Maximo = maximo,
            SomenteStaff = SomenteStaff,
            ValoresPermitidos = valoresPermitidos,
        };
        if (nova.ValidarValor(valorPadrao) is { } erroPadrao)
        {
            return erroPadrao;
        }

        var fora = valores
            .Where(v => !nova.PermiteEscopo(v.Escopo) || nova.ValidarValor(v.Valor) is not null)
            .Select(v => $"{v.Escopo} {v.Nome}")
            .ToList();
        if (fora.Count > 0)
        {
            return new Error(Error.Codigos.Conflito,
                $"Valores gravados ficariam fora da definição nova: {string.Join(", ", fora)}. Ajuste ou remova esses valores antes.");
        }

        var mudanca = new MudancaDefinicao(
            PadraoMudou: !JsonIgual(ValorPadrao, valorPadrao),
            EscoposMudaram: !EscoposPermitidos.Order().SequenceEqual(escoposPermitidos.Order()));
        (Descricao, ValorPadrao, Minimo, Maximo, ValoresPermitidos, EscoposPermitidos) =
            (nova.Descricao, valorPadrao, minimo, maximo, valoresPermitidos, escoposPermitidos);
        return Result<MudancaDefinicao>.Success(mudanca);
    }

    private static void AcrescentarErros(Dictionary<string, string[]> erros, string descricao, decimal? minimo, decimal? maximo,
        IReadOnlyList<EscopoParametro> escopos)
    {
        if (string.IsNullOrWhiteSpace(descricao) || descricao.Trim().Length > 500)
        {
            erros["descricao"] = ["Informe a descrição (até 500 caracteres)."];
        }

        if (minimo is { } min && maximo is { } max && min > max)
        {
            erros["minimo"] = ["O mínimo não pode passar do máximo."];
        }

        if (!escopos.Contains(EscopoParametro.Sistema) || escopos.Distinct().Count() != escopos.Count)
        {
            erros["escoposPermitidos"] = ["Inclua Sistema (o valor padrão) e não repita escopos."];
        }
    }

    private static bool JsonIgual(string a, string b)
    {
        using var x = JsonDocument.Parse(a);
        using var y = JsonDocument.Parse(b);
        return JsonElement.DeepEquals(x.RootElement, y.RootElement);
    }

    [GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[A-Za-z0-9]+)+\z", RegexOptions.CultureInvariant)]
    private static partial Regex PadraoChave();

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

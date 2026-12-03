using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>
/// Validador mínimo de JSON Schema (draft 2020-12) para os testes de contrato (spec 004, research R11). Cobre só as
/// palavras usadas nos schemas de <c>docs/contratos/</c>; <see cref="PalavrasDesconhecidas"/> acusa quando um schema
/// passa a usar outra, para o validador nunca aceitar em silêncio o que não sabe conferir.
/// </summary>
public sealed class ValidadorSchema(JsonNode raiz)
{
    private static readonly HashSet<string> _palavras = new(StringComparer.Ordinal)
    {
        "$schema", "$id", "$ref", "$defs", "title", "description", "type", "required", "properties",
        "additionalProperties", "enum", "const", "pattern", "minLength", "minItems", "uniqueItems", "items",
        "minimum", "propertyNames", "format",
    };

    /// <summary>Palavras cujo valor é um mapa de nome → schema (os nomes não são palavras do schema).</summary>
    private static readonly HashSet<string> _mapasDeSchemas = new(StringComparer.Ordinal) { "properties", "$defs" };

    public static string PastaContratos()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "Tarsys.Backoffice.sln")))
        {
            pasta = pasta.Parent;
        }

        return Path.Combine(pasta!.FullName, "docs", "contratos");
    }

    /// <summary>Lê um JSON de <c>docs/contratos/</c> (caminho relativo a essa pasta).</summary>
    public static JsonNode LerContrato(string caminho) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(PastaContratos(), caminho)))!;

    public static ValidadorSchema DoContrato(string caminho) => new(LerContrato(caminho));

    public static IReadOnlyList<string> PalavrasDesconhecidas(JsonNode schema)
    {
        var desconhecidas = new List<string>();
        Percorrer(schema, desconhecidas);
        return desconhecidas;
    }

    public IReadOnlyList<string> Validar(JsonNode? valor)
    {
        var erros = new List<string>();
        Validar(raiz, valor, "$", erros);
        return erros;
    }

    public IReadOnlyList<string> Validar(string json) => Validar(JsonNode.Parse(json));

    private static void Percorrer(JsonNode? no, List<string> desconhecidas)
    {
        if (no is not JsonObject objeto)
        {
            return;
        }

        foreach (var (chave, valor) in objeto)
        {
            if (!_palavras.Contains(chave))
            {
                desconhecidas.Add(chave);
                continue;
            }

            if (_mapasDeSchemas.Contains(chave) && valor is JsonObject mapa)
            {
                foreach (var (_, filho) in mapa)
                {
                    Percorrer(filho, desconhecidas);
                }
            }
            else if (chave is "items" or "additionalProperties" or "propertyNames")
            {
                Percorrer(valor, desconhecidas);
            }
        }
    }

    private void Validar(JsonNode schemaNo, JsonNode? valor, string caminho, List<string> erros)
    {
        if (schemaNo is JsonValue booleano && booleano.TryGetValue<bool>(out var aceita))
        {
            if (!aceita)
            {
                erros.Add($"{caminho}: não é permitido.");
            }

            return;
        }

        var schema = schemaNo.AsObject();
        if (schema["$ref"] is { } referencia)
        {
            Validar(Resolver(referencia.GetValue<string>()), valor, caminho, erros);
        }

        if (schema["type"] is { } tipo && !TipoConfere(tipo, valor))
        {
            erros.Add($"{caminho}: tipo {Tipo(valor)} não é {tipo.ToJsonString()}.");
            return;
        }

        if (schema["const"] is { } constante && !JsonNode.DeepEquals(constante, valor))
        {
            erros.Add($"{caminho}: deveria ser {constante.ToJsonString()}.");
        }

        if (schema["enum"] is JsonArray opcoes && !opcoes.Any(o => JsonNode.DeepEquals(o, valor)))
        {
            erros.Add($"{caminho}: {valor?.ToJsonString() ?? "null"} fora de {opcoes.ToJsonString()}.");
        }

        if (valor is JsonValue texto && texto.GetValueKind() == JsonValueKind.String)
        {
            ValidarTexto(schema, texto.GetValue<string>(), caminho, erros);
        }

        if (valor is JsonValue numero && numero.GetValueKind() == JsonValueKind.Number
            && schema["minimum"] is { } minimo && Numero(numero) < Numero(minimo))
        {
            erros.Add($"{caminho}: {numero} menor que {minimo}.");
        }

        if (valor is JsonArray lista)
        {
            ValidarLista(schema, lista, caminho, erros);
        }

        if (valor is JsonObject objeto)
        {
            ValidarObjeto(schema, objeto, caminho, erros);
        }
    }

    private static void ValidarTexto(JsonObject schema, string texto, string caminho, List<string> erros)
    {
        if (schema["minLength"] is { } minimo && texto.Length < minimo.GetValue<int>())
        {
            erros.Add($"{caminho}: texto menor que {minimo}.");
        }

        if (schema["pattern"] is { } padrao && !Regex.IsMatch(texto, padrao.GetValue<string>(), RegexOptions.None, TimeSpan.FromSeconds(1)))
        {
            erros.Add($"{caminho}: \"{texto}\" não segue {padrao}.");
        }

        var formatoValido = schema["format"]?.GetValue<string>() switch
        {
            "date-time" => DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) && texto.Contains('T', StringComparison.Ordinal),
            "uuid" => Guid.TryParseExact(texto, "D", out _),
            _ => true,
        };
        if (!formatoValido)
        {
            erros.Add($"{caminho}: \"{texto}\" não é {schema["format"]}.");
        }
    }

    private void ValidarLista(JsonObject schema, JsonArray lista, string caminho, List<string> erros)
    {
        if (schema["minItems"] is { } minimo && lista.Count < minimo.GetValue<int>())
        {
            erros.Add($"{caminho}: menos de {minimo} itens.");
        }

        if (schema["uniqueItems"]?.GetValue<bool>() == true
            && lista.Select(i => i?.ToJsonString()).Distinct(StringComparer.Ordinal).Count() != lista.Count)
        {
            erros.Add($"{caminho}: itens repetidos.");
        }

        if (schema["items"] is { } itens)
        {
            for (var i = 0; i < lista.Count; i++)
            {
                Validar(itens, lista[i], $"{caminho}[{i}]", erros);
            }
        }
    }

    private void ValidarObjeto(JsonObject schema, JsonObject objeto, string caminho, List<string> erros)
    {
        if (schema["required"] is JsonArray obrigatorios)
        {
            foreach (var nome in obrigatorios.Select(o => o!.GetValue<string>()).Where(n => !objeto.ContainsKey(n)))
            {
                erros.Add($"{caminho}.{nome}: obrigatório.");
            }
        }

        var propriedades = schema["properties"] as JsonObject;
        foreach (var (nome, filho) in objeto)
        {
            var caminhoFilho = $"{caminho}.{nome}";
            if (schema["propertyNames"] is { } nomes)
            {
                Validar(nomes, JsonValue.Create(nome), caminhoFilho, erros);
            }

            if (propriedades?[nome] is { } propriedade)
            {
                Validar(propriedade, filho, caminhoFilho, erros);
            }
            else if (schema["additionalProperties"] is { } adicionais)
            {
                Validar(adicionais, filho, caminhoFilho, erros);
            }
        }
    }

    private JsonNode Resolver(string referencia)
    {
        if (!referencia.StartsWith("#/", StringComparison.Ordinal))
        {
            throw new NotSupportedException($"Só $ref local: {referencia}");
        }

        JsonNode atual = raiz;
        foreach (var parte in referencia[2..].Split('/'))
        {
            atual = atual[parte] ?? throw new InvalidOperationException($"$ref não encontrado: {referencia}");
        }

        return atual;
    }

    private static bool TipoConfere(JsonNode tipo, JsonNode? valor) => tipo switch
    {
        JsonArray tipos => tipos.Any(t => TipoConfere(t!, valor)),
        _ => tipo.GetValue<string>() switch
        {
            "integer" => valor is JsonValue v && v.GetValueKind() == JsonValueKind.Number && decimal.IsInteger(Numero(v)),
            var nome => Tipo(valor) == nome || (nome == "number" && Tipo(valor) == "integer"),
        },
    };

    private static decimal Numero(JsonNode numero) => decimal.Parse(numero.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);

    private static string Tipo(JsonNode? valor) => valor switch
    {
        null => "null",
        JsonObject => "object",
        JsonArray => "array",
        JsonValue v => v.GetValueKind() switch
        {
            JsonValueKind.String => "string",
            JsonValueKind.True or JsonValueKind.False => "boolean",
            JsonValueKind.Number => decimal.IsInteger(Numero(v)) ? "integer" : "number",
            _ => "null",
        },
        _ => "null",
    };
}

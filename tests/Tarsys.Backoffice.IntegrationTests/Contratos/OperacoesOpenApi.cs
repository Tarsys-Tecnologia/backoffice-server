using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// Compara as operações (método + caminho) de um contrato OpenAPI da spec com as do OpenAPI gerado pela API (Art. VII).
/// Um caminho com <c>{acao}</c> vira um caminho por valor do enum (no contrato) ou do pattern da rota (no gerado).
/// </summary>
internal static partial class OperacoesOpenApi
{
    [GeneratedRegex(@"^  (/api/v1/\S+):\s*$")]
    private static partial Regex Caminho();

    [GeneratedRegex(@"^    (get|post|put|delete|patch):")]
    private static partial Regex Metodo();

    [GeneratedRegex(@"name: acao,.*enum: \[([^\]]+)\]")]
    private static partial Regex EnumAcao();

    [GeneratedRegex(@"\{acao\}")]
    private static partial Regex ParametroAcao();

    private static string Raiz()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "Tarsys.Backoffice.sln")))
        {
            pasta = pasta.Parent;
        }

        return pasta!.FullName;
    }

    private static string PastaContratos(string spec) => Path.Combine(Raiz(), "specs", spec, "contracts");

    /// <summary>Operações do contrato <paramref name="arquivo"/> em <c>specs/{spec}/contracts</c>.</summary>
    public static HashSet<string> DoContrato(string spec, string arquivo) => Ler(Path.Combine(PastaContratos(spec), arquivo));

    /// <summary>Operações do contrato em <c>docs/contratos/{arquivo}</c>.</summary>
    public static HashSet<string> DosDocs(string arquivo) => Ler(Path.Combine(Raiz(), "docs", "contratos", arquivo));

    private static HashSet<string> Ler(string caminhoDoArquivo)
    {
        // O enum de acao pode vir antes do método (parâmetro do caminho) ou depois (parâmetro da operação): expande no fim.
        var lidas = new List<(string Verbo, string Caminho)>();
        var acoes = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string? atual = null;
        foreach (var linha in File.ReadLines(caminhoDoArquivo))
        {
            if (Caminho().Match(linha) is { Success: true } caminho)
            {
                atual = caminho.Groups[1].Value;
            }
            else if (atual is not null && EnumAcao().Match(linha) is { Success: true } enumAcao)
            {
                acoes[atual] = [.. enumAcao.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries)];
            }
            else if (atual is not null && Metodo().Match(linha) is { Success: true } metodo)
            {
                lidas.Add((metodo.Groups[1].Value.ToUpperInvariant(), atual));
            }
        }

        var operacoes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (verbo, caminho) in lidas)
        {
            if (!ParametroAcao().IsMatch(caminho))
            {
                operacoes.Add($"{verbo} {caminho}");
                continue;
            }

            acoes.Should().ContainKey(caminho, $"{caminho} declara o enum de acao");
            foreach (var acao in acoes[caminho])
            {
                operacoes.Add($"{verbo} {ParametroAcao().Replace(caminho, acao)}");
            }
        }

        return operacoes;
    }

    /// <summary>Operações do <c>/openapi/v1.json</c> cujos caminhos passam no filtro.</summary>
    public static async Task<HashSet<string>> GeradasAsync(BackofficeFactory factory, Func<string, bool> filtro)
    {
        ArgumentNullException.ThrowIfNull(factory);
        using var json = JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken));
        var operacoes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var caminho in json.RootElement.GetProperty("paths").EnumerateObject().Where(p => filtro(p.Name)))
        {
            foreach (var metodo in caminho.Value.EnumerateObject().Where(m => m.Name is "get" or "post" or "put" or "delete" or "patch"))
            {
                var verbo = metodo.Name.ToUpperInvariant();
                if (!ParametroAcao().IsMatch(caminho.Name))
                {
                    operacoes.Add($"{verbo} {caminho.Name}");
                    continue;
                }

                // {acao} restrito por regex na rota: o OpenAPI gerado leva o pattern ^(a|b)$.
                var padrao = metodo.Value.GetProperty("parameters").EnumerateArray()
                    .Single(p => p.GetProperty("name").GetString() == "acao")
                    .GetProperty("schema").GetProperty("pattern").GetString()!;
                foreach (var acao in padrao.Trim('^', '$', '(', ')').Split('|'))
                {
                    operacoes.Add($"{verbo} {ParametroAcao().Replace(caminho.Name, acao)}");
                }
            }
        }

        return operacoes;
    }
}

using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// T075 (spec 003): as rotas e métodos da API de autenticação e da API de acessos do staff são exatamente os dos
/// contratos <c>specs/003-login-unico/contracts/autenticacao-api.openapi.yaml</c> e
/// <c>staff-acessos-api.openapi.yaml</c> (Art. VII). O OIDC (<c>/connect/*</c>) segue <c>oidc.md</c> e é coberto
/// pelos testes de fluxo. Os campos de cada resposta são cobertos pelos testes de cada história.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed partial class ContratoLoginUnicoTests(BackofficeFactory factory)
{
    [GeneratedRegex(@"^  (/api/v1/\S+):\s*$")]
    private static partial Regex Caminho();

    [GeneratedRegex(@"^    (get|post|put|delete|patch):")]
    private static partial Regex Metodo();

    [GeneratedRegex(@"name: acao,.*enum: \[([^\]]+)\]")]
    private static partial Regex EnumAcao();

    [GeneratedRegex(@"\{acao\}")]
    private static partial Regex ParametroAcao();

    private static string Pasta()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "Tarsys.Backoffice.sln")))
        {
            pasta = pasta.Parent;
        }

        return Path.Combine(pasta!.FullName, "specs", "003-login-unico", "contracts");
    }

    /// <summary>Operações do contrato; um caminho com <c>{acao}</c> vira um caminho por valor do enum.</summary>
    private static HashSet<string> OperacoesDoContrato(string arquivo)
    {
        var operacoes = new HashSet<string>(StringComparer.Ordinal);
        string? atual = null;
        string[] acoes = [];
        foreach (var linha in File.ReadLines(Path.Combine(Pasta(), arquivo)))
        {
            if (Caminho().Match(linha) is { Success: true } caminho)
            {
                atual = caminho.Groups[1].Value;
                acoes = [];
            }
            else if (EnumAcao().Match(linha) is { Success: true } enumAcao)
            {
                acoes = [.. enumAcao.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries)];
            }
            else if (atual is not null && Metodo().Match(linha) is { Success: true } metodo)
            {
                var verbo = metodo.Groups[1].Value.ToUpperInvariant();
                if (ParametroAcao().IsMatch(atual))
                {
                    acoes.Should().NotBeEmpty($"{atual} declara o enum de acao");
                    foreach (var acao in acoes)
                    {
                        operacoes.Add($"{verbo} {ParametroAcao().Replace(atual, acao)}");
                    }
                }
                else
                {
                    operacoes.Add($"{verbo} {atual}");
                }
            }
        }

        return operacoes;
    }

    private async Task<HashSet<string>> OperacoesGeradasAsync(Func<string, bool> filtro)
    {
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

    [Fact]
    public async Task Autenticacao_OpenApiGeradoTemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesDoContrato("autenticacao-api.openapi.yaml");
        var geradas = await OperacoesGeradasAsync(c => c.StartsWith("/api/v1/autenticacao", StringComparison.Ordinal));

        contrato.Should().HaveCount(10);
        geradas.Should().BeEquivalentTo(contrato);
    }

    [Fact]
    public async Task StaffAcessos_OpenApiGeradoTemExatamenteAsOperacoesDoContrato()
    {
        var contrato = OperacoesDoContrato("staff-acessos-api.openapi.yaml");
        var geradas = await OperacoesGeradasAsync(c => c.Contains("/acessos", StringComparison.Ordinal));

        contrato.Should().HaveCount(8);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// T054 (spec 002): as rotas e métodos da API do staff são exatamente os do contrato
/// <c>specs/002-cadastro-minimo-staff/contracts/staff-api.openapi.yaml</c> (Art. VII). Os campos de cada
/// resposta são cobertos pelos testes de cada história.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed partial class ContratoStaffTests(BackofficeFactory factory)
{
    private static readonly string[] _prefixosStaff = ["/api/v1/empresas", "/api/v1/licencas", "/api/v1/produtos"];

    [GeneratedRegex(@"^  (/api/v1/\S+):\s*$")]
    private static partial Regex Caminho();

    [GeneratedRegex(@"^    (get|post|put|delete|patch):")]
    private static partial Regex Metodo();

    private static HashSet<string> OperacoesDoContrato()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "Tarsys.Backoffice.sln")))
        {
            pasta = pasta.Parent;
        }

        var arquivo = Path.Combine(pasta!.FullName, "specs", "002-cadastro-minimo-staff", "contracts", "staff-api.openapi.yaml");
        var operacoes = new HashSet<string>(StringComparer.Ordinal);
        string? atual = null;
        foreach (var linha in File.ReadLines(arquivo))
        {
            if (Caminho().Match(linha) is { Success: true } caminho)
            {
                atual = caminho.Groups[1].Value;
            }
            else if (atual is not null && Metodo().Match(linha) is { Success: true } metodo)
            {
                operacoes.Add($"{metodo.Groups[1].Value.ToUpperInvariant()} {atual}");
            }
        }

        return operacoes;
    }

    [Fact]
    public async Task OpenApiGerado_TemExatamenteAsOperacoesDoContrato()
    {
        using var json = JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken));
        var geradas = json.RootElement.GetProperty("paths").EnumerateObject()
            .Where(p => _prefixosStaff.Any(prefixo => p.Name.StartsWith(prefixo, StringComparison.Ordinal)))
            .Where(p => !p.Name.Contains("/acessos", StringComparison.Ordinal)) // acessos: contrato da 003 (staff-acessos-api)
            .Where(p => !p.Name.Contains("/produtos/", StringComparison.Ordinal)) // provisionar: contrato da 004 (staff-produtos-api, T037)
            .Where(p => !p.Name.Contains("/modulos", StringComparison.Ordinal) && !p.Name.Contains("/parametros", StringComparison.Ordinal)) // 007 (planos-parametros-api, T029)
            .Where(p => p.Name is not ("/api/v1/empresas/{id}/desativar" or "/api/v1/empresas/{id}/reativar")) // situação da empresa: 004
            .Where(p => !p.Name.EndsWith("/mensalidade", StringComparison.Ordinal) && !p.Name.Contains("/cobranca", StringComparison.Ordinal)
                        && !p.Name.EndsWith("/isencao", StringComparison.Ordinal)) // cobrança: contrato da 008 (cobranca-api)
            .Where(p => !p.Name.Contains("/credenciais-integracao", StringComparison.Ordinal)) // 009: fixadas por ContratoCredenciaisIntegracaoTests
            .SelectMany(p => p.Value.EnumerateObject().Select(m => $"{m.Name.ToUpperInvariant()} {p.Name}"))
            .Where(o => o != "POST /api/v1/produtos") // cadastro de produtos: docs/contratos/produtos-api.openapi.yaml
            .ToHashSet(StringComparer.Ordinal);

        var contrato = OperacoesDoContrato();

        contrato.Should().HaveCount(12);
        geradas.Should().BeEquivalentTo(contrato);
    }
}

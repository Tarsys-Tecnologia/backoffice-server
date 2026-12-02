using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Seguranca;

/// <summary>T057 (spec 002, Art. XI): contato, documento e a chave do staff nunca aparecem no log, nem no caminho de erro.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LogsSemDadosDeContatoTests(BackofficeFactory factory)
{
    [Fact]
    public async Task CriarEditarEmCorridaEInvalido_NadaDoContatoNemAChaveNoLog()
    {
        var marca = Guid.NewGuid().ToString("N")[..10];
        var email = $"contato.{marca}@exemplo.test";
        var nomeContato = $"Pessoa{marca}";
        var telefone = $"+55{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}";
        var codigo = EmpresasTests.CodigoNovo();
        var cliente = EmpresasTests.ClienteStaff(factory);
        var ct = TestContext.Current.CancellationToken;
        object Corpo(string? emailDoCorpo = null) => new
        {
            codigo,
            nome = "Empresa do log",
            documento = "12ABC34501DE35",
            contato = new { nome = nomeContato, email = emailDoCorpo ?? email, telefone },
            unidades = new[] { new { nome = "Matriz" } },
        };

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => cliente.PostAsJsonAsync("/api/v1/empresas", Corpo(), ct)));
        await cliente.PostAsJsonAsync("/api/v1/empresas", Corpo($"invalido-{marca}"), ct);

        var logs = factory.Logs.TextoCompleto();
        logs.Should().NotContain(marca);
        logs.Should().NotContain(telefone);
        logs.Should().NotContain("12ABC34501DE35");
        logs.Should().NotContain(BackofficeFactory.ChaveStaffTeste);
    }
}

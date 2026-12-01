using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Pipeline;

/// <summary>Research R2 (spec 002): violação de índice único vira código do catálogo, inclusive em corrida.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class UnicidadeTests(BackofficeFactory factory)
{
    [Fact]
    public async Task RequisicoesSimultaneas_MesmoCodigo_UmaCriaEAsOutrasRecebemOCodigoDoCatalogo()
    {
        var codigo = $"corrida-{Guid.NewGuid():N}";
        var cliente = factory.CreateClient();

        var respostas = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            cliente.PostAsJsonAsync("/api/v1/exemplos/unicos", new { codigo }, TestContext.Current.CancellationToken)));

        respostas.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        var recusadas = respostas.Where(r => r.StatusCode != HttpStatusCode.Created).ToList();
        recusadas.Should().HaveCount(7).And.AllSatisfy(r => r.StatusCode.Should().Be(HttpStatusCode.Conflict));
        foreach (var resposta in recusadas)
        {
            using var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            corpo.RootElement.GetProperty("code").GetString().Should().Be("CONFLITO");
        }

        (await factory.ConsultarAsync<long>($"select count(*) from teste.\"Unico\" where \"Codigo\" = '{codigo}'")).Should().Be(1);
    }
}

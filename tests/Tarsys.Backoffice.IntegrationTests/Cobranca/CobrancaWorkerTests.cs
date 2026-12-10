using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T028 (spec 008, US4, research R8): com <c>Cobranca:Ativa=true</c> o worker roda o processo diário ao subir.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class CobrancaWorkerTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    [Fact]
    public async Task Ligado_GeraAFaturaDoDia()
    {
        var pagante = await _cenario.PaganteAsync();
        var vencimento = CenarioCobranca.Hoje().AddDays(2);
        await factory.ConsultarAsync<int>(
            $"update gestao.\"Licenca\" set \"ProximoVencimento\" = '{vencimento:yyyy-MM-dd}' where \"Id\" = '{pagante.Licenca}' returning 1");

        await using (var ligado = factory.WithWebHostBuilder(b => b.UseSetting("Cobranca:Ativa", "true")))
        {
            using var _ = ligado.CreateClient();
            var fim = DateTimeOffset.UtcNow.AddSeconds(30);
            while ((await _cenario.FaturasAsync(pagante.Licenca)).Count < 2 && DateTimeOffset.UtcNow < fim)
            {
                await Task.Delay(250, TestContext.Current.CancellationToken);
            }
        }

        (await _cenario.FaturasAsync(pagante.Licenca)).Should().HaveCount(2).And.Contain(f => f.Vencimento == vencimento);
    }
}

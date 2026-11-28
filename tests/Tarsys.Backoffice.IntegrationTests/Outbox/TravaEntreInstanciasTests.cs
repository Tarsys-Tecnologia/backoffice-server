using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Outbox;

/// <summary>FR-012 e cenário US2-5: duas instâncias no mesmo banco não entregam o mesmo evento duas vezes.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class TravaEntreInstanciasTests(BackofficeFactory factory)
{
    [Fact]
    public async Task DoisWorkersAoMesmoTempo_EntregamCadaEventoUmaVez()
    {
        var relogio = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var receptor = new ReceptorWebhookFalso();
        var a = OutboxApoio.Processador(factory, "TESTE-TRAVA", "trava.local", relogio, "instancia-a", receptor);
        var b = OutboxApoio.Processador(factory, "TESTE-TRAVA", "trava.local", relogio, "instancia-b", receptor);
        var ids = new List<Guid>();
        for (var i = 0; i < 60; i++)
        {
            ids.Add(await OutboxApoio.InserirEventoAsync(factory, "TESTE-TRAVA", relogio.GetUtcNow()));
        }

        var ct = TestContext.Current.CancellationToken;
        await Task.WhenAll(
            Task.Run(async () => { for (var i = 0; i < 5; i++) { await a.ProcessarLoteAsync(ct); } }, ct),
            Task.Run(async () => { for (var i = 0; i < 5; i++) { await b.ProcessarLoteAsync(ct); } }, ct));

        var entregasPorEvento = receptor.Recebidos.GroupBy(r => r.Headers["X-Tarsys-Event-Id"]).ToDictionary(g => g.Key, g => g.Count());
        entregasPorEvento.Should().HaveCount(60);
        entregasPorEvento.Values.Should().AllSatisfy(n => n.Should().Be(1));
        foreach (var id in ids)
        {
            (await OutboxApoio.LerAsync(factory, id)).Status.Should().Be("Entregue");
        }
    }

    [Fact]
    public async Task ReservaVencida_DeInstanciaQueMorreu_EhRetomadaPorOutra()
    {
        var relogio = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var receptor = new ReceptorWebhookFalso();
        var morta = OutboxApoio.Processador(factory, "TESTE-RESERVA", "reserva.local", relogio, "morta", receptor);
        var viva = OutboxApoio.Processador(factory, "TESTE-RESERVA", "reserva.local", relogio, "viva", receptor);
        var id = await OutboxApoio.InserirEventoAsync(factory, "TESTE-RESERVA", relogio.GetUtcNow());

        var reservados = await morta.ReservarAsync(TestContext.Current.CancellationToken); // reserva e "morre" sem entregar
        reservados.Select(r => r.Id).Should().Contain(id);

        await viva.ProcessarLoteAsync(TestContext.Current.CancellationToken);
        receptor.Recebidos.Should().BeEmpty("a reserva de 1 min ainda vale");

        relogio.Advance(TimeSpan.FromMinutes(2));
        await viva.ProcessarLoteAsync(TestContext.Current.CancellationToken);

        (await OutboxApoio.LerAsync(factory, id)).Status.Should().Be("Entregue");
        receptor.Recebidos.Should().ContainSingle();
    }
}

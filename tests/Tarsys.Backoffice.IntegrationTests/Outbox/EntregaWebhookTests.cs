using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using Serilog.Events;
using Tarsys.Backoffice.Infrastructure.Outbox;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Outbox;

/// <summary>US2: evento chega ao produto assinado, mesmo se o produto cair (cenários US2-1 a US2-4, SC-001, SC-002, FR-011a).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class EntregaWebhookTests(BackofficeFactory factory)
{
    [Fact]
    public async Task CommandComEvento_WorkerEntregaComOsCincoHeadersEAssinaturaValida_EmMenosDe10s()
    {
        var cliente = factory.CreateClient();
        var correlationId = $"entrega-{Guid.NewGuid():N}";
        using var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/v1/exemplos")
        {
            Content = JsonContent.Create(new { nome = "com evento", destinoEvento = BackofficeFactory.DestinoTeste }),
        };
        pedido.Headers.Add("X-Correlation-Id", correlationId);
        var inicio = DateTimeOffset.UtcNow;

        var resposta = await cliente.SendAsync(pedido, TestContext.Current.CancellationToken);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);

        WebhookRecebido? recebido = null;
        while (recebido is null && DateTimeOffset.UtcNow - inicio < TimeSpan.FromSeconds(10))
        {
            recebido = factory.Receptor.Recebidos.FirstOrDefault(r => r.Headers.GetValueOrDefault("X-Correlation-Id") == correlationId);
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }

        recebido.Should().NotBeNull("o worker deve entregar em menos de 10 s (SC-001)");
        recebido!.Url.Host.Should().Be("receptor-teste.local");
        recebido.Headers.Keys.Should().Contain(["X-Tarsys-Event-Id", "X-Tarsys-Event-Type", "X-Tarsys-Timestamp", "X-Tarsys-Signature", "X-Correlation-Id"]);
        recebido.Headers["X-Tarsys-Event-Type"].Should().Be("ExemploCriado");
        var timestamp = long.Parse(recebido.Headers["X-Tarsys-Timestamp"], System.Globalization.CultureInfo.InvariantCulture);
        AssinaturaWebhook.Validar(BackofficeFactory.SegredoTeste, timestamp, recebido.Corpo, recebido.Headers["X-Tarsys-Signature"])
            .Should().BeTrue("o receptor valida a assinatura como o CRM");

        using var corpo = JsonDocument.Parse(recebido.Corpo);
        corpo.RootElement.GetProperty("eventId").GetString().Should().Be(recebido.Headers["X-Tarsys-Event-Id"]);
        corpo.RootElement.GetProperty("eventType").GetString().Should().Be("ExemploCriado");
        corpo.RootElement.GetProperty("version").GetInt32().Should().Be(1);
        corpo.RootElement.GetProperty("correlationId").GetString().Should().Be(correlationId);
        corpo.RootElement.GetProperty("nome").GetString().Should().Be("com evento");
    }

    [Fact]
    public async Task CommandQueFalhaDepoisDeGravarEvento_NaoDeixaNadaNaOutbox()
    {
        var cliente = factory.CreateClient();
        var correlationId = $"rollback-{Guid.NewGuid():N}";
        using var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/v1/exemplos/falhar")
        {
            Content = JsonContent.Create(new { nome = "nao fica", destinoEvento = BackofficeFactory.DestinoTeste }),
        };
        pedido.Headers.Add("X-Correlation-Id", correlationId);

        var resposta = await cliente.SendAsync(pedido, TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"OutboxMensagem\" where \"CorrelationId\" = '{correlationId}'"))
            .Should().Be(0);
    }

    [Fact]
    public async Task ReceptorForaDoAr_RepeteNosIntervalos_EEntregaQuandoVolta()
    {
        var relogio = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var receptor = new ReceptorWebhookFalso();
        var noAr = false;
        receptor.Responder("retry.local", () => noAr ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable);
        var processador = OutboxApoio.Processador(factory, "TESTE-RETRY", "retry.local", relogio, "p1", receptor);
        var id = await OutboxApoio.InserirEventoAsync(factory, "TESTE-RETRY", relogio.GetUtcNow());

        await processador.ProcessarLoteAsync(TestContext.Current.CancellationToken);
        var depoisDa1 = await OutboxApoio.LerAsync(factory, id);
        depoisDa1.Status.Should().Be("Pendente");
        depoisDa1.Tentativas.Should().Be(1);
        depoisDa1.Proxima.Should().BeCloseTo(relogio.GetUtcNow().AddMinutes(1), TimeSpan.FromSeconds(1));

        await processador.ProcessarLoteAsync(TestContext.Current.CancellationToken); // antes do prazo: não tenta
        receptor.Recebidos.Should().HaveCount(1);

        relogio.Advance(TimeSpan.FromMinutes(1));
        noAr = true;
        await processador.ProcessarLoteAsync(TestContext.Current.CancellationToken);

        (await OutboxApoio.LerAsync(factory, id)).Status.Should().Be("Entregue");
        receptor.Recebidos.Should().HaveCount(2);
    }

    [Fact]
    public async Task ReceptorSempreForaDoAr_DepoisDaUltimaRetentativa_ViraFalhou()
    {
        var relogio = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var receptor = new ReceptorWebhookFalso();
        receptor.Responder("caido.local", () => null); // timeout / rede
        var processador = OutboxApoio.Processador(factory, "TESTE-CAIDO", "caido.local", relogio, "p1", receptor);
        var id = await OutboxApoio.InserirEventoAsync(factory, "TESTE-CAIDO", relogio.GetUtcNow());

        foreach (var atraso in new[] { 0, 1, 5, 15, 60, 360 })
        {
            relogio.Advance(TimeSpan.FromMinutes(atraso));
            await processador.ProcessarLoteAsync(TestContext.Current.CancellationToken);
        }

        var final = await OutboxApoio.LerAsync(factory, id);
        final.Status.Should().Be("Falhou");
        final.Tentativas.Should().Be(6);
        receptor.Recebidos.Should().HaveCount(6);
    }

    [Fact]
    public async Task Receptor4xx_FalhaDireto_ComLogDeErroSemConteudoEMetrica()
    {
        var medidas = new List<long>();
        using var ouvinte = new MeterListener();
        ouvinte.InstrumentPublished = (instrumento, l) =>
        {
            if (instrumento.Meter.Name == MetricasOutbox.NomeMeter && instrumento.Name == MetricasOutbox.NomeFalhou)
            {
                l.EnableMeasurementEvents(instrumento);
            }
        };
        ouvinte.SetMeasurementEventCallback<long>((_, valor, _, _) => medidas.Add(valor));
        ouvinte.Start();

        var relogio = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var receptor = new ReceptorWebhookFalso();
        receptor.Responder("recusa.local", () => HttpStatusCode.BadRequest);
        var processador = OutboxApoio.Processador(factory, "TESTE-4XX", "recusa.local", relogio, "p1", receptor);
        var id = await OutboxApoio.InserirEventoAsync(factory, "TESTE-4XX", relogio.GetUtcNow());

        await processador.ProcessarLoteAsync(TestContext.Current.CancellationToken);

        var final = await OutboxApoio.LerAsync(factory, id);
        final.Status.Should().Be("Falhou");
        final.Tentativas.Should().Be(1);
        receptor.Recebidos.Should().HaveCount(1);
        medidas.Should().Contain(1);
        var erros = factory.Logs.Eventos.Where(e => e.Level == LogEventLevel.Error && e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture).Contains(id.ToString(), StringComparison.Ordinal)).ToList();
        erros.Should().NotBeEmpty();
        factory.Logs.TextoCompleto().Should().NotContain("conteudo-privado");
    }
}

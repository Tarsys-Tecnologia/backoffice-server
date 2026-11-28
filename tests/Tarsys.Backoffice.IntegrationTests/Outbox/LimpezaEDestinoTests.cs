using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Serilog.Events;
using Tarsys.Backoffice.Infrastructure.Outbox;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Outbox;

[Collection(ColecaoBackoffice.Nome)]
public sealed class LimpezaEDestinoTests(BackofficeFactory factory)
{
    [Fact]
    public async Task DestinoNaoConfigurado_FicaPendenteSemContarTentativa_ComLogDeAviso()
    {
        var id = await OutboxApoio.InserirEventoAsync(factory, "DESCONHECIDO", DateTimeOffset.UtcNow.AddSeconds(-1));

        var limite = DateTimeOffset.UtcNow.AddSeconds(8);
        while (DateTimeOffset.UtcNow < limite
               && !factory.Logs.Eventos.Any(e => e.Level == LogEventLevel.Warning
                   && e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("DESCONHECIDO", StringComparison.Ordinal)))
        {
            await Task.Delay(250, TestContext.Current.CancellationToken);
        }

        var estado = await OutboxApoio.LerAsync(factory, id);
        estado.Status.Should().Be("Pendente");
        estado.Tentativas.Should().Be(0);
        factory.Logs.Eventos.Should().Contain(e => e.Level == LogEventLevel.Warning
            && e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("DESCONHECIDO", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Limpeza_ApagaSoEntreguesComMaisDe30Dias_ENaoTocaAuditoria()
    {
        var agora = new DateTimeOffset(2030, 1, 31, 12, 0, 0, TimeSpan.Zero);
        var antigo = await InserirProcessadoAsync("Entregue", agora.AddDays(-31));
        var recente = await InserirProcessadoAsync("Entregue", agora.AddDays(-29));
        var falhouAntigo = await InserirProcessadoAsync("Falhou", agora.AddDays(-60));
        var auditoriasAntes = await factory.ConsultarAsync<long>("select count(*) from comum.\"Auditoria\"");

        var limpeza = new LimpezaOutbox(
            factory.Services.GetRequiredService<NpgsqlDataSource>(),
            Options.Create(new OutboxOpcoes { RetencaoEntreguesDias = 30 }),
            new FakeTimeProvider(agora),
            factory.Services.GetRequiredService<ILogger<LimpezaOutbox>>());

        await limpeza.LimparAsync(TestContext.Current.CancellationToken);

        (await Existe(antigo)).Should().BeFalse();
        (await Existe(recente)).Should().BeTrue();
        (await Existe(falhouAntigo)).Should().BeTrue();
        (await factory.ConsultarAsync<long>("select count(*) from comum.\"Auditoria\"")).Should().Be(auditoriasAntes);
    }

    private async Task<Guid> InserirProcessadoAsync(string status, DateTimeOffset processadoEm)
    {
        var id = Guid.CreateVersion7();
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("""
            insert into comum."OutboxMensagem"
              ("Id","Tipo","Destino","Conteudo","CorrelationId","CriadoEm","Status","Tentativas","ProximaTentativaEm","ProcessadoEm")
            values (@id,'Webhook','LIMPEZA','{}','corr',@em,@status,1,@em,@em)
            """, conexao);
        comando.Parameters.AddWithValue("id", id);
        comando.Parameters.AddWithValue("status", status);
        comando.Parameters.AddWithValue("em", processadoEm);
        await comando.ExecuteNonQueryAsync();
        return id;
    }

    private async Task<bool> Existe(Guid id) =>
        await factory.ConsultarAsync<long>($"select count(*) from comum.\"OutboxMensagem\" where \"Id\" = '{id}'") == 1;
}

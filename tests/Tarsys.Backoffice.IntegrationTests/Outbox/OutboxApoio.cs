using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Tarsys.Backoffice.Infrastructure.Outbox;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Outbox;

/// <summary>Monta processadores "manuais" (fora do worker em segundo plano), com relógio e destino próprios.</summary>
internal static class OutboxApoio
{
    public static ProcessadorOutbox Processador(
        BackofficeFactory factory, string destino, string host, TimeProvider relogio, string instancia,
        HttpMessageHandler? receptor = null)
    {
        var opcoes = Options.Create(new OutboxOpcoes
        {
            Destinos = { [destino] = new DestinoWebhook { Url = new Uri($"https://{host}/webhooks"), Segredo = BackofficeFactory.SegredoTeste } },
        });
        var http = new HttpClient(receptor ?? factory.Receptor, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(10) };
        return new ProcessadorOutbox(
            factory.Services.GetRequiredService<NpgsqlDataSource>(),
            new EntregadorWebhook(http),
            opcoes,
            factory.Services.GetRequiredService<ILogger<ProcessadorOutbox>>(),
            relogio,
            factory.Services.GetRequiredService<MetricasOutbox>(),
            instancia);
    }

    /// <summary>Insere um evento pendente direto no banco e devolve o id.</summary>
    public static async Task<Guid> InserirEventoAsync(BackofficeFactory factory, string destino, DateTimeOffset agora)
    {
        var id = Guid.CreateVersion7();
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("""
            insert into comum."OutboxMensagem"
              ("Id","Tipo","Destino","EventType","Versao","Conteudo","CorrelationId","CriadoEm","Status","Tentativas","ProximaTentativaEm")
            values (@id,'Webhook',@destino,'ExemploCriado',1,@conteudo,'corr-teste',@agora,'Pendente',0,@agora)
            """, conexao);
        comando.Parameters.AddWithValue("id", id);
        comando.Parameters.AddWithValue("destino", destino);
        comando.Parameters.AddWithValue("conteudo", $$"""{"eventId":"{{id}}","eventType":"ExemploCriado","version":1,"marcador":"conteudo-privado"}""");
        comando.Parameters.AddWithValue("agora", agora);
        await comando.ExecuteNonQueryAsync();
        return id;
    }

    public static async Task<(string Status, int Tentativas, DateTimeOffset Proxima)> LerAsync(BackofficeFactory factory, Guid id)
    {
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(
            """select "Status","Tentativas","ProximaTentativaEm" from comum."OutboxMensagem" where "Id" = @id""", conexao);
        comando.Parameters.AddWithValue("id", id);
        await using var leitor = await comando.ExecuteReaderAsync();
        await leitor.ReadAsync();
        return (leitor.GetString(0), leitor.GetInt32(1), leitor.GetFieldValue<DateTimeOffset>(2));
    }
}

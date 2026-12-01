using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Infrastructure.Email;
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

    /// <summary>Processador só de e-mail, com SMTP e destino próprios (o worker em segundo plano não pega esse destino).</summary>
    public static ProcessadorOutbox ProcessadorEmail(
        BackofficeFactory factory, string destinoEmail, string host, int porta, TimeProvider relogio, string instancia)
    {
        var opcoesEmail = Options.Create(new EmailOpcoes
        {
            Destino = destinoEmail,
            Smtp = new SmtpOpcoes { Host = host, Porta = porta, Seguranca = SegurancaSmtp.Nenhuma },
            Remetente = new RemetenteEmail { Email = BackofficeFactory.RemetenteTeste },
        });
        var envio = new EnvioEmailSmtp(opcoesEmail, factory.Services.GetRequiredService<ILogger<EnvioEmailSmtp>>());
        var email = new EntregadorEmail(envio, factory.Services.GetRequiredService<ICifra>(), opcoesEmail);
        return new ProcessadorOutbox(
            factory.Services.GetRequiredService<NpgsqlDataSource>(),
            new EntregadorWebhook(new HttpClient(factory.Receptor, disposeHandler: false)),
            Options.Create(new OutboxOpcoes()),
            factory.Services.GetRequiredService<ILogger<ProcessadorOutbox>>(),
            relogio,
            factory.Services.GetRequiredService<MetricasOutbox>(),
            instancia,
            email);
    }

    /// <summary>Insere um e-mail pendente (cifrado como a fila faz) e devolve o id.</summary>
    public static async Task<Guid> InserirEmailAsync(BackofficeFactory factory, MensagemEmail mensagem, DateTimeOffset agora, string destino)
    {
        var id = Guid.CreateVersion7();
        var conteudo = factory.Services.GetRequiredService<ICifra>().Proteger(System.Text.Json.JsonSerializer.Serialize(mensagem));
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("""
            insert into comum."OutboxMensagem"
              ("Id","Tipo","Destino","Conteudo","CorrelationId","CriadoEm","Status","Tentativas","ProximaTentativaEm")
            values (@id,'Email',@destino,@conteudo,'corr-email',@agora,'Pendente',0,@agora)
            """, conexao);
        comando.Parameters.AddWithValue("id", id);
        comando.Parameters.AddWithValue("destino", destino);
        comando.Parameters.AddWithValue("conteudo", conteudo);
        comando.Parameters.AddWithValue("agora", agora);
        await comando.ExecuteNonQueryAsync();
        return id;
    }
}

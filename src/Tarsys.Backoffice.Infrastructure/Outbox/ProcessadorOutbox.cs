using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Tarsys.Backoffice.Infrastructure.Email;
using Tarsys.Backoffice.Infrastructure.Persistence.Comum;

namespace Tarsys.Backoffice.Infrastructure.Outbox;

/// <summary>
/// Um ciclo da outbox: reserva um lote com <c>FOR UPDATE SKIP LOCKED</c> e prazo (research R6), entrega fora da
/// transação e grava o desfecho. Seguro com várias instâncias da API no mesmo banco (FR-012).
/// </summary>
public sealed partial class ProcessadorOutbox(
    NpgsqlDataSource banco,
    EntregadorWebhook entregador,
    IOptions<OutboxOpcoes> opcoes,
    ILogger<ProcessadorOutbox> logger,
    TimeProvider relogio,
    MetricasOutbox metricas,
    string? instancia = null,
    EntregadorEmail? email = null)
{
    private readonly string _instancia = instancia ?? $"{Environment.MachineName}:{Environment.ProcessId}";

    /// <summary>Processa um lote e devolve quantos eventos foram tentados.</summary>
    public async Task<int> ProcessarLoteAsync(CancellationToken ct)
    {
        await AvisarDestinosNaoConfiguradosAsync(ct).ConfigureAwait(false);
        var lote = await ReservarAsync(ct).ConfigureAwait(false);
        foreach (var mensagem in lote)
        {
            await EntregarAsync(mensagem, ct).ConfigureAwait(false);
        }

        return lote.Count;
    }

    /// <summary>Reserva até <see cref="OutboxOpcoes.TamanhoLote"/> eventos pendentes dos destinos configurados.</summary>
    public async Task<IReadOnlyList<OutboxMensagem>> ReservarAsync(CancellationToken ct)
    {
        var destinos = DestinosConfigurados();
        var destinoEmail = email is { Configurado: true } ? email.Destino : null;
        if (destinos.Length == 0 && destinoEmail is null)
        {
            return [];
        }

        var agora = relogio.GetUtcNow();
        await using var comando = banco.CreateCommand("""
            update comum."OutboxMensagem" o
               set "BloqueadoAte" = @ate, "BloqueadoPor" = @instancia
             where o."Id" in (
                   select "Id" from comum."OutboxMensagem"
                    where "Status" = 'Pendente'
                      and "ProximaTentativaEm" <= @agora
                      and ("BloqueadoAte" is null or "BloqueadoAte" < @agora)
                      and (("Tipo" = 'Webhook' and "Destino" = any(@destinos))
                           or ("Tipo" = 'Email' and "Destino" = @destinoEmail))
                    order by "CriadoEm"
                    limit @lote
                    for update skip locked)
            returning o."Id", o."Destino", o."EventType", o."Conteudo", o."CorrelationId", o."Tentativas", o."Tipo"
            """);
        comando.Parameters.AddWithValue("ate", agora.AddSeconds(opcoes.Value.ReservaSegundos));
        comando.Parameters.AddWithValue("instancia", _instancia);
        comando.Parameters.AddWithValue("agora", agora);
        comando.Parameters.AddWithValue("destinos", destinos);
        comando.Parameters.Add(new NpgsqlParameter<string?>("destinoEmail", destinoEmail));
        comando.Parameters.AddWithValue("lote", opcoes.Value.TamanhoLote);

        var reservados = new List<OutboxMensagem>();
        await using var leitor = await comando.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await leitor.ReadAsync(ct).ConfigureAwait(false))
        {
            reservados.Add(new OutboxMensagem
            {
                Id = leitor.GetGuid(0),
                Destino = leitor.GetString(1),
                EventType = leitor.IsDBNull(2) ? null : leitor.GetString(2),
                Conteudo = leitor.GetString(3),
                CorrelationId = leitor.GetString(4),
                Tentativas = leitor.GetInt32(5),
                Tipo = leitor.GetString(6),
            });
        }

        return reservados;
    }

    private async Task EntregarAsync(OutboxMensagem mensagem, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        DesfechoEntrega desfecho;
        string? erro;
        string rotulo;
        if (mensagem.Tipo == TiposOutbox.Email)
        {
            (desfecho, erro, rotulo) = await email!.EntregarAsync(mensagem, ct).ConfigureAwait(false);
        }
        else
        {
            var destino = opcoes.Value.Destinos[mensagem.Destino];
            var status = await entregador.EntregarAsync(destino, mensagem, agora.ToUnixTimeSeconds(), ct).ConfigureAwait(false);
            desfecho = PoliticaRetentativa.Classificar(status);
            erro = status is null ? "timeout ou erro de rede" : $"HTTP {(int)status.Value}";
            rotulo = mensagem.EventType ?? "-";
        }

        var falhas = mensagem.Tentativas + 1;
        erro ??= "-";

        switch (desfecho)
        {
            case DesfechoEntrega.Entregue:
                await GravarAsync(mensagem.Id, StatusOutbox.Entregue, falhas, agora, agora, null, ct).ConfigureAwait(false);
                break;
            case DesfechoEntrega.Repetir when !PoliticaRetentativa.Esgotou(falhas):
                await GravarAsync(mensagem.Id, StatusOutbox.Pendente, falhas, agora.Add(PoliticaRetentativa.Atraso(falhas)), null, erro, ct)
                    .ConfigureAwait(false);
                LogRetentativa(logger, mensagem.Id, mensagem.Destino, erro, falhas);
                break;
            default:
                await GravarAsync(mensagem.Id, StatusOutbox.Falhou, falhas, agora, agora, erro, ct).ConfigureAwait(false);
                metricas.RegistrarFalha(mensagem.Tipo, mensagem.Destino);
                LogFalhou(logger, mensagem.Id, rotulo, mensagem.Destino, erro, falhas);
                break;
        }
    }

    private async Task GravarAsync(
        Guid id, string status, int tentativas, DateTimeOffset proxima, DateTimeOffset? processadoEm, string? erro, CancellationToken ct)
    {
        await using var comando = banco.CreateCommand("""
            update comum."OutboxMensagem"
               set "Status" = @status, "Tentativas" = @tentativas, "ProximaTentativaEm" = @proxima,
                   "ProcessadoEm" = @processado, "UltimoErro" = @erro, "BloqueadoAte" = null, "BloqueadoPor" = null
             where "Id" = @id
            """);
        comando.Parameters.AddWithValue("id", id);
        comando.Parameters.AddWithValue("status", status);
        comando.Parameters.AddWithValue("tentativas", tentativas);
        comando.Parameters.AddWithValue("proxima", proxima);
        comando.Parameters.AddWithValue("processado", (object?)processadoEm ?? DBNull.Value);
        comando.Parameters.AddWithValue("erro", (object?)erro ?? DBNull.Value);
        await comando.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private async Task AvisarDestinosNaoConfiguradosAsync(CancellationToken ct)
    {
        await using var comando = banco.CreateCommand("""
            select "Destino", count(*) from comum."OutboxMensagem"
             where "Status" = 'Pendente' and "Tipo" = 'Webhook' and not ("Destino" = any(@destinos))
             group by "Destino"
            """);
        comando.Parameters.AddWithValue("destinos", DestinosConfigurados());
        await using var leitor = await comando.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await leitor.ReadAsync(ct).ConfigureAwait(false))
        {
            LogDestinoNaoConfigurado(logger, leitor.GetString(0), leitor.GetInt64(1));
        }
    }

    private string[] DestinosConfigurados() =>
        [.. opcoes.Value.Destinos.Where(d => d.Value.Configurado).Select(d => d.Key)];

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox: evento {EventoId} para {Destino} falhou ({Erro}), tentativa {Tentativa}; será repetido")]
    private static partial void LogRetentativa(ILogger logger, Guid eventoId, string destino, string erro, int tentativa);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox: evento {EventoId} ({EventType}) para {Destino} virou Falhou ({Erro}) depois de {Tentativas} tentativa(s); precisa de reenvio manual")]
    private static partial void LogFalhou(ILogger logger, Guid eventoId, string eventType, string destino, string erro, int tentativas);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox: {Quantidade} evento(s) pendente(s) para o destino {Destino}, que não está configurado")]
    private static partial void LogDestinoNaoConfigurado(ILogger logger, string destino, long quantidade);
}

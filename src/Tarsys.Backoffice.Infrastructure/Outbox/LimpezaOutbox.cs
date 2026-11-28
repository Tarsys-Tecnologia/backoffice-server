using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Tarsys.Backoffice.Infrastructure.Outbox;

/// <summary>Apaga eventos <c>Entregue</c> mais antigos que a retenção (FR-012a). Nunca toca <c>Falhou</c> nem a auditoria.</summary>
public sealed partial class LimpezaOutbox(NpgsqlDataSource banco, IOptions<OutboxOpcoes> opcoes, TimeProvider relogio,
    ILogger<LimpezaOutbox> logger)
{
    private const int _lote = 1000;

    public async Task<int> LimparAsync(CancellationToken ct)
    {
        var limite = relogio.GetUtcNow().AddDays(-opcoes.Value.RetencaoEntreguesDias);
        var total = 0;
        int apagados;
        do
        {
            await using var comando = banco.CreateCommand("""
                delete from comum."OutboxMensagem"
                 where "Id" in (select "Id" from comum."OutboxMensagem"
                                 where "Status" = 'Entregue' and "ProcessadoEm" < @limite
                                 limit @lote)
                """);
            comando.Parameters.AddWithValue("limite", limite);
            comando.Parameters.AddWithValue("lote", _lote);
            apagados = await comando.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            total += apagados;
        }
        while (apagados == _lote);

        LogLimpeza(logger, total, limite);
        return total;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox: limpeza apagou {Quantidade} evento(s) entregue(s) antes de {Limite}")]
    private static partial void LogLimpeza(ILogger logger, int quantidade, DateTimeOffset limite);
}

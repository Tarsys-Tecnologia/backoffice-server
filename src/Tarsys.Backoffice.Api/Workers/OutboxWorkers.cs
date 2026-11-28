using Microsoft.Extensions.Options;
using Tarsys.Backoffice.Infrastructure.Outbox;

namespace Tarsys.Backoffice.Api.Workers;

/// <summary>Worker que roda o <see cref="ProcessadorOutbox"/> a cada <see cref="OutboxOpcoes.IntervaloSegundos"/>.</summary>
public sealed partial class OutboxWorker(IServiceScopeFactory escopos, IOptions<OutboxOpcoes> opcoes, TimeProvider relogio,
    ILogger<OutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, opcoes.Value.IntervaloSegundos)), relogio);
        do
        {
            try
            {
                await using var escopo = escopos.CreateAsyncScope();
                var processador = escopo.ServiceProvider.GetRequiredService<ProcessadorOutbox>();
                while (await processador.ProcessarLoteAsync(stoppingToken).ConfigureAwait(false) >= opcoes.Value.TamanhoLote)
                {
                    // lote cheio: há mais eventos; continua sem esperar o próximo tique
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogErroCiclo(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox: erro no ciclo do worker")]
    private static partial void LogErroCiclo(ILogger logger, Exception ex);
}

/// <summary>Roda a <see cref="LimpezaOutbox"/> uma vez por dia.</summary>
public sealed partial class LimpezaOutboxWorker(IServiceScopeFactory escopos, TimeProvider relogio, ILogger<LimpezaOutboxWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1), relogio);
        do
        {
            try
            {
                await using var escopo = escopos.CreateAsyncScope();
                await escopo.ServiceProvider.GetRequiredService<LimpezaOutbox>().LimparAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogErro(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox: erro na limpeza diária")]
    private static partial void LogErro(ILogger logger, Exception ex);
}

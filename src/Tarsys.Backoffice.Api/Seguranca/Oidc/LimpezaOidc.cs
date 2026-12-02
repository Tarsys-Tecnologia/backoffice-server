using OpenIddict.Abstractions;

namespace Tarsys.Backoffice.Api.Seguranca.Oidc;

/// <summary>
/// Uma vez por dia apaga os tokens e autorizações do OpenIddict que já não valem (usados, revogados ou vencidos) há mais de
/// um dia (research R3 da spec 003). Sem Quartz: um <see cref="BackgroundService"/> simples.
/// </summary>
public sealed partial class LimpezaOidc(IServiceProvider services, TimeProvider relogio, ILogger<LimpezaOidc> logger) : BackgroundService
{
    private static readonly TimeSpan _intervalo = TimeSpan.FromDays(1);

    public static async Task LimparAsync(IServiceProvider services, DateTimeOffset limite, CancellationToken ct)
    {
        await using var escopo = services.CreateAsyncScope();
        await escopo.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().PruneAsync(limite, ct).ConfigureAwait(false);
        await escopo.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>().PruneAsync(limite, ct).ConfigureAwait(false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(_intervalo, relogio, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await LimparAsync(services, relogio.GetUtcNow().AddDays(-1), stoppingToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // A limpeza falhar não pode derrubar a API; tenta de novo no dia seguinte.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                LogFalhou(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "OIDC: limpeza diária de tokens falhou")]
    private static partial void LogFalhou(ILogger logger, Exception ex);
}

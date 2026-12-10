using Microsoft.Extensions.Options;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;

namespace Tarsys.Backoffice.Api.Workers;

/// <summary>
/// Processo diário de cobrança (spec 008, research R8): a cada <see cref="CobrancaOpcoes.IntervaloMinutos"/> roda as cinco
/// etapas, cada uma no próprio escopo e na própria transação. Só é registrado com <c>Cobranca:Ativa=true</c>. Uma etapa que
/// falha vai para o log e não impede as outras.
/// </summary>
public sealed partial class CobrancaWorker(IServiceScopeFactory escopos, IOptions<CobrancaOpcoes> opcoes, TimeProvider relogio,
    ILogger<CobrancaWorker> logger) : BackgroundService
{
    private static readonly (string Nome, Func<DateTimeOffset, ICommand<ResultadoEtapa>> Criar)[] _etapas =
    [
        ("gerar", agora => new GerarFaturasDoDiaCommand(agora)),
        ("vencidas", agora => new MarcarVencidasCommand(agora)),
        ("lembretes", agora => new EnviarLembretesCommand(agora)),
        ("suspender", agora => new SuspenderInadimplentesCommand(agora)),
        ("conciliar", agora => new ConciliarCobrancasCommand(agora)),
    ];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, opcoes.Value.IntervaloMinutos)), relogio);
        do
        {
            foreach (var (nome, criar) in _etapas)
            {
                try
                {
                    await using var escopo = escopos.CreateAsyncScope();
                    var resultado = await escopo.ServiceProvider.GetRequiredService<IDispatcher>()
                        .Send(criar(relogio.GetUtcNow()), stoppingToken).ConfigureAwait(false);
                    if (!resultado.IsSuccess)
                    {
                        LogFalhaEtapa(logger, nome, resultado.Error!.Message);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogErroEtapa(logger, nome, ex);
                }
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cobrança: a etapa {Etapa} falhou: {Motivo}")]
    private static partial void LogFalhaEtapa(ILogger logger, string etapa, string motivo);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cobrança: erro na etapa {Etapa}")]
    private static partial void LogErroEtapa(ILogger logger, string etapa, Exception ex);
}

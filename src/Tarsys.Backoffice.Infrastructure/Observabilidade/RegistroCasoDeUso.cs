using Microsoft.Extensions.Logging;
using Tarsys.Backoffice.Application.Abstractions;

namespace Tarsys.Backoffice.Infrastructure.Observabilidade;

/// <summary>Log estruturado de cada caso de uso (nome, duração, código da falha). Nunca o conteúdo (Art. XI).</summary>
public sealed partial class RegistroCasoDeUso(ILogger<RegistroCasoDeUso> logger) : IRegistroCasoDeUso
{
    public void Concluido(string casoDeUso, double duracaoMs) => LogConcluido(logger, casoDeUso, duracaoMs);

    public void Falhou(string casoDeUso, string codigo, double duracaoMs) => LogFalhou(logger, casoDeUso, codigo, duracaoMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Caso de uso {CasoDeUso} concluído em {DuracaoMs} ms")]
    private static partial void LogConcluido(ILogger logger, string casoDeUso, double duracaoMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Caso de uso {CasoDeUso} falhou com {Codigo} em {DuracaoMs} ms")]
    private static partial void LogFalhou(ILogger logger, string casoDeUso, string codigo, double duracaoMs);
}

using Microsoft.AspNetCore.Diagnostics;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Api.Middlewares;

/// <summary>Exceção não tratada → 500 <c>ERRO_INTERNO</c> sem detalhe interno; o log guarda tudo com o CorrelationId (FR-003).</summary>
public sealed partial class ExcecaoGlobal(ILogger<ExcecaoGlobal> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        LogExcecao(logger, exception, httpContext.Request.Path);

        var problema = Problemas.Criar(httpContext, new Error(Error.Codigos.ErroInterno, "Erro interno."));
        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(problema, (System.Text.Json.JsonSerializerOptions?)null,
            "application/problem+json", cancellationToken).ConfigureAwait(false);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Erro não tratado em {Caminho}")]
    private static partial void LogExcecao(ILogger logger, Exception exception, string caminho);
}

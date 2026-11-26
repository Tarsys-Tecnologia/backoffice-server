using System.Text.RegularExpressions;
using Serilog.Context;

namespace Tarsys.Backoffice.Api.Middlewares;

/// <summary>
/// Lê <c>X-Correlation-Id</c> (até 64 caracteres <c>[A-Za-z0-9._-]</c>) ou gera um novo; devolve no response
/// e coloca no escopo do log (FR-004, contracts/README.md).
/// </summary>
public sealed partial class CorrelacaoMiddleware(RequestDelegate next)
{
    public const string Header = "X-Correlation-Id";
    public const string ChaveItem = "CorrelationId";

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var recebido = context.Request.Headers[Header].ToString();
        var correlationId = FormatoValido().IsMatch(recebido) ? recebido : Guid.CreateVersion7().ToString("N");

        context.Items[ChaveItem] = correlationId;
        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[Header] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(ChaveItem, correlationId))
        {
            await next(context).ConfigureAwait(false);
        }
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex FormatoValido();
}

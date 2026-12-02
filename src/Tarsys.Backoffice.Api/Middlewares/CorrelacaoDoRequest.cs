using Tarsys.Backoffice.Application.Abstractions;

namespace Tarsys.Backoffice.Api.Middlewares;

/// <summary>Correlação do request HTTP atual, definida pelo <see cref="CorrelacaoMiddleware"/>.</summary>
/// <summary>IP e navegador do request HTTP atual (o IP já passou pelo <c>UseProxyConfiavel</c>).</summary>
public sealed class OrigemDoRequest(IHttpContextAccessor acessor) : IOrigemRequest
{
    public string? Ip => acessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? Navegador => acessor.HttpContext?.Request.Headers.UserAgent.ToString() is { Length: > 0 } agente ? agente : null;
}

public sealed class CorrelacaoDoRequest(IHttpContextAccessor acessor) : ICorrelacao
{
    private readonly string _fallback = Guid.CreateVersion7().ToString("N");

    public string Id => acessor.HttpContext?.Items[CorrelacaoMiddleware.ChaveItem] as string ?? _fallback;
}

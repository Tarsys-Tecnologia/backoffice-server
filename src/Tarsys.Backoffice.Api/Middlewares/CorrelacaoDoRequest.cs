using Tarsys.Backoffice.Application.Abstractions;

namespace Tarsys.Backoffice.Api.Middlewares;

/// <summary>Correlação do request HTTP atual, definida pelo <see cref="CorrelacaoMiddleware"/>.</summary>
public sealed class CorrelacaoDoRequest(IHttpContextAccessor acessor) : ICorrelacao
{
    private readonly string _fallback = Guid.CreateVersion7().ToString("N");

    public string Id => acessor.HttpContext?.Items[CorrelacaoMiddleware.ChaveItem] as string ?? _fallback;
}

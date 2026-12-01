using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Infrastructure.Seguranca;

namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>
/// Usuário do request a partir das claims (<c>sub</c>, <c>name</c>, <c>tenant_id</c>). Sem usuário autenticado
/// (jobs, rotas públicas), é o sistema (FR-009 da 001). Na 003 as claims passam a vir do token do OpenIddict.
/// </summary>
public sealed class UsuarioDoRequest(IHttpContextAccessor acessor) : IUsuarioAtual
{
    private System.Security.Claims.ClaimsPrincipal? Usuario =>
        acessor.HttpContext?.User is { Identity.IsAuthenticated: true } usuario ? usuario : null;

    public Guid? AcessoId => Guid.TryParse(Usuario?.FindFirst("sub")?.Value, out var id) ? id : null;

    public Guid? EmpresaId => Guid.TryParse(Usuario?.FindFirst("tenant_id")?.Value, out var id) ? id : null;

    public string Nome => Usuario?.FindFirst("name")?.Value ?? UsuarioSistema.NomeSistema;
}

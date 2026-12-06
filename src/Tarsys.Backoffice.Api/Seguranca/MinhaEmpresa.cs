using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using Tarsys.Backoffice.Api.Seguranca.Oidc;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;

namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>
/// Área "Minha empresa" (spec 005, FR-001, research R2): token de pessoa do próprio Backoffice (<c>aud</c> BACKOFFICE),
/// do cliente <c>conta-web</c>, com o escopo <c>backoffice.acessos</c> e cargo Administrador ou Gerente. A checagem fina
/// (acesso ativo, cargo e unidades atuais) é do <see cref="ResolvedorAtor"/>, que relê o banco a cada pedido.
/// </summary>
public static class MinhaEmpresa
{
    public const string Politica = "MinhaEmpresa";

    private static readonly string[] _cargos = ["Administrador", "Gerente"];

    /// <summary>Quem pede e a empresa, das claims <c>sub</c> e <c>tenant_id</c> do token (FR-002).</summary>
    public static (Guid EmpresaId, Solicitante Solicitante) QuemPede(ClaimsPrincipal usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return Guid.TryParse(usuario.FindFirst("tenant_id")?.Value, out var empresa)
               && Guid.TryParse(usuario.FindFirst(OpenIddictConstants.Claims.Subject)?.Value, out var acesso)
            ? (empresa, Solicitante.Cliente(acesso))
            : throw new InvalidOperationException("Token da área Minha empresa sem sub ou tenant_id: a política deveria ter recusado.");
    }

    public static AuthorizationBuilder AddMinhaEmpresa(this AuthorizationBuilder autorizacao)
    {
        ArgumentNullException.ThrowIfNull(autorizacao);
        autorizacao.Services.AddSingleton<IAuthorizationHandler, MinhaEmpresaHandler>();
        return autorizacao.AddPolicy(Politica, p => p
            .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .AddRequirements(new MinhaEmpresaRequisito()));
    }

    internal static bool Atende(ClaimsPrincipal usuario) =>
        usuario.HasClaim(OpenIddictConstants.Claims.Audience, AcessoStaff.AudienciaBackoffice)
        && ServicoConfiguracao.ClienteDe(usuario) == ClientesOidc.Conta
        && TemEscopo(usuario)
        && usuario.FindFirst(AcessoStaff.ClaimCargo)?.Value is { } cargo && _cargos.Contains(cargo, StringComparer.Ordinal)
        && Guid.TryParse(usuario.FindFirst("tenant_id")?.Value, out _)
        && Guid.TryParse(usuario.FindFirst(OpenIddictConstants.Claims.Subject)?.Value, out _);

    private static bool TemEscopo(ClaimsPrincipal usuario) =>
        usuario.HasScope(EscoposOidc.BackofficeAcessos)
        || usuario.FindAll(OpenIddictConstants.Claims.Scope)
            .Any(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(EscoposOidc.BackofficeAcessos, StringComparer.Ordinal));
}

/// <summary>Requisito da política <see cref="MinhaEmpresa.Politica"/>.</summary>
public sealed class MinhaEmpresaRequisito : IAuthorizationRequirement;

public sealed class MinhaEmpresaHandler : AuthorizationHandler<MinhaEmpresaRequisito>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, MinhaEmpresaRequisito requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (MinhaEmpresa.Atende(context.User))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

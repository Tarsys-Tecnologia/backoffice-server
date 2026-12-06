using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>
/// Acesso de serviço à configuração do tenant (spec 004, research R4): token do próprio Backoffice (<c>aud</c>
/// BACKOFFICE), emitido por client credentials a um cliente de serviço, com o escopo <c>backoffice.configuracao</c>.
/// Cada serviço lê só o seu produto (FR-002).
/// </summary>
public static class ServicoConfiguracao
{
    public const string Politica = "ServicoConfiguracao";

    private static readonly Dictionary<string, string> _produtoDoCliente = new(StringComparer.Ordinal)
    {
        [ClientesServico.CrmApi] = ProdutoTarsys.Crm,
        [ClientesServico.BotApi] = ProdutoTarsys.TarsysBot,
    };

    /// <summary>Produto que o cliente de serviço pode ler; nulo para quem não é serviço.</summary>
    public static string? ProdutoDoCliente(string? clienteId) =>
        clienteId is not null && _produtoDoCliente.TryGetValue(clienteId, out var produto) ? produto : null;

    public static string? ClienteDe(ClaimsPrincipal usuario) =>
        usuario?.FindFirst(OpenIddictConstants.Claims.ClientId)?.Value;

    public static AuthorizationBuilder AddServicoConfiguracao(this AuthorizationBuilder autorizacao)
    {
        ArgumentNullException.ThrowIfNull(autorizacao);
        autorizacao.Services.AddSingleton<IAuthorizationHandler, ServicoConfiguracaoHandler>();
        autorizacao.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, RespostaDeAutorizacao>();
        return autorizacao.AddPolicy(Politica, p => p
            .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .AddRequirements(new ServicoConfiguracaoRequisito()));
    }
}

/// <summary>Requisito da política <see cref="ServicoConfiguracao.Politica"/>.</summary>
public sealed class ServicoConfiguracaoRequisito : IAuthorizationRequirement;

public sealed class ServicoConfiguracaoHandler : AuthorizationHandler<ServicoConfiguracaoRequisito>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ServicoConfiguracaoRequisito requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        var usuario = context.User;
        if (usuario.HasClaim(OpenIddictConstants.Claims.Audience, AcessoStaff.AudienciaBackoffice)
            && ServicoConfiguracao.ProdutoDoCliente(ServicoConfiguracao.ClienteDe(usuario)) is not null
            && TemEscopo(usuario))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }

    private static bool TemEscopo(ClaimsPrincipal usuario) =>
        usuario.HasScope(ClientesServico.EscopoConfiguracao)
        || usuario.FindAll(OpenIddictConstants.Claims.Scope)
            .Any(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(ClientesServico.EscopoConfiguracao, StringComparer.Ordinal));
}

/// <summary>
/// 401 e 403 das políticas de serviço (contracts/configuracao-api) e da área "Minha empresa" (spec 005) em ProblemDetails
/// com o <c>code</c> do catálogo; as outras políticas seguem o tratamento padrão.
/// </summary>
public sealed class RespostaDeAutorizacao : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _padrao = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(authorizeResult);
        var servico = policy.Requirements.OfType<ServicoConfiguracaoRequisito>().Any();
        if ((!servico && !policy.Requirements.OfType<MinhaEmpresaRequisito>().Any()) || authorizeResult.Succeeded)
        {
            await _padrao.HandleAsync(next, context, policy, authorizeResult).ConfigureAwait(false);
            return;
        }

        var (status, erro) = authorizeResult.Challenged
            ? (StatusCodes.Status401Unauthorized, new Error(Error.Codigos.NaoAutorizado, servico ? "Token de serviço ausente, vencido ou inválido." : "Token ausente, vencido ou inválido."))
            : (StatusCodes.Status403Forbidden, new Error(Error.Codigos.Proibido,
                servico ? "Este token não lê a configuração." : "Este token não serve para a área Minha empresa."));
        if (authorizeResult.Challenged)
        {
            context.Response.Headers.WWWAuthenticate = "Bearer";
        }

        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(Problemas.Criar(context, erro), (System.Text.Json.JsonSerializerOptions?)null,
            "application/problem+json").ConfigureAwait(false);
    }
}

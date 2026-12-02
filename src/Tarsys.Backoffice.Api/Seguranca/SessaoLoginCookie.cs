using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>
/// Cookie da sessão em <c>login.tarsys.com.br</c> (<c>tarsys.sessao</c>, research R4 e R8 da spec 003): carrega só o id da
/// <c>SessaoLogin</c>; httpOnly, Secure, <c>SameSite=Lax</c>. O estado da sessão (etapa, ocioso, máximo) fica no banco.
/// Só em Staging os dois cookies saem <c>SameSite=None</c>, para o front de login de outra origem (FR-011a).
/// </summary>
public static class SessaoLoginCookie
{
    public const string Esquema = "SessaoLogin";
    public const string NomeCookie = "tarsys.sessao";
    public const string NomeCookieCsrf = "tarsys.csrf";
    public const string CabecalhoCsrf = "X-CSRF-TOKEN";
    public const string ClaimSessao = "sessao_id";

    public static AuthenticationBuilder AddSessaoLogin(this AuthenticationBuilder builder, IHostEnvironment ambiente)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(ambiente);
        var entreOrigens = ambiente.IsStaging();
        builder.Services.AddAntiforgery(o =>
        {
            o.HeaderName = CabecalhoCsrf;
            o.Cookie.Name = NomeCookieCsrf;
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = entreOrigens ? SameSiteMode.None : SameSiteMode.Strict;
            o.Cookie.Path = "/";
        });
        return builder.AddCookie(Esquema, o =>
        {
            o.Cookie.Name = NomeCookie;
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = entreOrigens ? SameSiteMode.None : SameSiteMode.Lax;
            o.Cookie.Path = "/";
            o.Events.OnRedirectToLogin = c =>
            {
                c.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
        });
    }

    public static async Task<Guid?> SessaoIdAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var resultado = await contexto.AuthenticateAsync(Esquema).ConfigureAwait(false);
        return Guid.TryParse(resultado.Principal?.FindFirstValue(ClaimSessao), out var id) ? id : null;
    }

    public static Task GravarAsync(HttpContext contexto, Guid sessaoId) =>
        contexto.SignInAsync(Esquema, new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimSessao, sessaoId.ToString())], Esquema)), new AuthenticationProperties { IsPersistent = false });
}

/// <summary>Exige o token antiforgery no header <c>X-CSRF-TOKEN</c> (fluxo 00 §3): falta ou erro → 400 <c>VALIDACAO</c> com <c>errors.csrf</c>.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class ExigeCsrfAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
        if (!await antiforgery.IsRequestValidAsync(context.HttpContext).ConfigureAwait(false))
        {
            var problema = Problemas.Criar(context.HttpContext, Error.Validacao(new Dictionary<string, string[]>
            {
                ["csrf"] = ["Recarregue a sessão (GET /api/v1/autenticacao/sessao) e envie o X-CSRF-TOKEN."],
            }));
            context.Result = new ObjectResult(problema) { StatusCode = problema.Status, ContentTypes = { "application/problem+json" } };
            return;
        }

        await next().ConfigureAwait(false);
    }
}

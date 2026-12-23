using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;
using Tarsys.Backoffice.Application.Identidade.Features.Suporte;
using Tarsys.Backoffice.Domain.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Tarsys.Backoffice.Api.Controllers.Identidade;

/// <summary>
/// Endpoints OIDC em passthrough (ADR-0003, research R3): o OpenIddict valida o protocolo; aqui só se decide quem recebe
/// token, pelas regras do caso de uso <see cref="EmitirTokenCommand"/>.
/// </summary>
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class OidcController(IDispatcher dispatcher, IConfiguration configuracao) : ControllerBase
{
    /// <summary>Parâmetro do authorize com o id da sessão de suporte (spec 006, FR-008).</summary>
    public const string ParametroSuporte = "suporte_sessao_id";

    /// <summary>Claim interna (código e refresh token) com o id da sessão de suporte; não vai para o access token (research R5).</summary>
    public const string ClaimSuporte = "suporte_sessao_id";

    [HttpGet("~/connect/authorize")]
    [HttpPost("~/connect/authorize")]
    public async Task<IActionResult> Autorizar(CancellationToken ct)
    {
        var pedido = HttpContext.GetOpenIddictServerRequest()
                     ?? throw new InvalidOperationException("Pedido OIDC ausente.");
        var sessaoId = await SessaoLoginCookie.SessaoIdAsync(HttpContext);
        // Modo suporte (spec 006, research R4): o front do produto repassa o id que o painel colocou na URL de entrada.
        Guid? suporteId = null;
        if ((string?)pedido.GetParameter(ParametroSuporte) is { } textoSuporte)
        {
            if (!Guid.TryParse(textoSuporte, out var lido))
            {
                return await RecusarSuporteAsync(sessaoId, null, "IdInvalido", ct);
            }

            suporteId = lido;
        }

        var dados = sessaoId is { } id
            ? await dispatcher.Send(new EmitirTokenCommand(id, pedido.ClientId ?? string.Empty, suporteId, Entrada: true), ct)
            : null;
        if (dados is not { IsSuccess: true })
        {
            if (dados?.Error is { } erro && RecusaSuporte.Motivo(erro) is { } motivo)
            {
                return await RecusarSuporteAsync(sessaoId, suporteId, motivo, ct);
            }

            if (dados?.Error?.Code == Error.Codigos.Proibido)
            {
                return Recusar(Errors.AccessDenied, dados.Error.Message);
            }

            // prompt=none: o front do produto pediu para entrar sem tela; sem sessão, volta login_required (fluxo 01).
            return pedido.HasPromptValue(PromptValues.None)
                ? Recusar(Errors.LoginRequired, "Sem sessão de login.")
                : ParaOFrontDeLogin();
        }

        return SignIn(Principal(dados.Value, pedido.GetScopes()), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    [HttpPost("~/connect/token")]
    public async Task<IActionResult> Token(CancellationToken ct)
    {
        var pedido = HttpContext.GetOpenIddictServerRequest()
                     ?? throw new InvalidOperationException("Pedido OIDC ausente.");
        if (pedido.IsClientCredentialsGrantType())
        {
            return await TokenDeServicoAsync(pedido, ct);
        }

        if (!pedido.IsAuthorizationCodeGrantType() && !pedido.IsRefreshTokenGrantType())
        {
            return Recusar(Errors.UnsupportedGrantType, "Fluxo não suportado.");
        }

        var autenticado = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        if (!Guid.TryParse(autenticado.Principal?.GetClaim(SessaoLoginCookie.ClaimSessao), out var sessaoId))
        {
            return Recusar(Errors.InvalidGrant, "Sessão de login ausente.");
        }

        // A cada troca de código e renovação as regras são conferidas de novo (acesso, produto, licença; ocioso e máximo na US5).
        // No modo suporte, inclusive a sessão de suporte: encerrada ou vencida não renova (research R4, R6).
        Guid? suporteId = Guid.TryParse(autenticado.Principal!.GetClaim(ClaimSuporte), out var lido) ? lido : null;
        var dados = await dispatcher.Send(new EmitirTokenCommand(sessaoId, pedido.ClientId ?? string.Empty, suporteId), ct);
        return dados.IsSuccess
            ? SignIn(Principal(dados.Value, autenticado.Principal!.GetScopes()), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)
            : Recusar(Errors.InvalidGrant, dados.Error!.Message);
    }

    [HttpGet("~/connect/logout")]
    [HttpPost("~/connect/logout")]
    public async Task<IActionResult> Sair(CancellationToken ct)
    {
        // Encerra a sessão de login: todos os produtos abertos nela deixam de renovar (spec FR-021).
        await dispatcher.Send(new EncerrarSessaoCommand(await SessaoLoginCookie.SessaoIdAsync(HttpContext)), ct);
        await HttpContext.SignOutAsync(SessaoLoginCookie.Esquema);
        // Sem post_logout_redirect_uri, volta para o front de login; com um não cadastrado, o OpenIddict recusa antes (invalid_request).
        var front = configuracao["Login:UrlFront"] ?? "/";
        return SignOut(new AuthenticationProperties { RedirectUri = front }, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>Recusa do authorize de suporte: registro com o motivo interno, descrição genérica para fora (research R7).</summary>
    private async Task<IActionResult> RecusarSuporteAsync(Guid? sessaoLoginId, Guid? suporteId, string motivo, CancellationToken ct)
    {
        await dispatcher.Send(new RegistrarRecusaSuporteCommand(sessaoLoginId, suporteId, motivo), ct);
        return Recusar(Errors.AccessDenied, RecusaSuporte.Descricao);
    }

    private RedirectResult ParaOFrontDeLogin()
    {
        var urlFront = configuracao["Login:UrlFront"] ?? throw new InvalidOperationException("Defina Login:UrlFront.");
        var parametros = Request.HasFormContentType
            ? Request.Form.Select(p => new KeyValuePair<string, string?>(p.Key, p.Value.ToString()))
            : Request.Query.Select(p => new KeyValuePair<string, string?>(p.Key, p.Value.ToString()));
        // O retorno é sempre o próprio /connect/authorize, montado aqui (nunca vem do cliente).
        var retorno = "/connect/authorize" + Microsoft.AspNetCore.Http.QueryString.Create(parametros).ToUriComponent();
        return Redirect($"{urlFront}?retorno={Uri.EscapeDataString(retorno)}");
    }

    /// <summary>
    /// Client credentials (US8): o OpenIddict já conferiu o segredo, a permissão do fluxo e o escopo pedido. O token leva
    /// <c>sub</c> = id do cliente, sem empresa nem pessoa (docs/contratos/token.md).
    /// </summary>
    private async Task<IActionResult> TokenDeServicoAsync(OpenIddictRequest pedido, CancellationToken ct)
    {
        var cliente = pedido.ClientId ?? string.Empty;
        var dados = await dispatcher.Query(new EmitirTokenServicoQuery(cliente), ct);
        if (!dados.IsSuccess)
        {
            // Credencial de empresa desativada ou revogada: o OpenIddict aceitou o segredo, mas o cliente deixou de valer (spec 009).
            return Recusar(dados.Error!.Code is ClientesServico.EmpresaInativa or ClientesServico.CredencialRevogada ? Errors.InvalidClient : Errors.UnauthorizedClient, dados.Error.Message);
        }

        var pedidos = pedido.GetScopes();
        var identidade = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identidade.SetClaim(Claims.Subject, cliente);
        if (dados.Value.EmpresaId is { } empresaId)
        {
            identidade.SetClaim("tenant_id", empresaId.ToString());
        }

        identidade.SetScopes(pedidos.IsDefaultOrEmpty ? [.. dados.Value.Escopos] : pedidos.Intersect(dados.Value.Escopos));
        identidade.SetAudiences(dados.Value.Audiencia);
        identidade.SetAccessTokenLifetime(dados.Value.ValidadeAccessToken);
        identidade.SetDestinations(_ => [Destinations.AccessToken]);
        return SignIn(new ClaimsPrincipal(identidade), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private ForbidResult Recusar(string erro, string descricao) =>
        Forbid(new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = erro,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = descricao,
        }), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

    /// <summary>Lista como array JSON no token, mesmo com um item só (contrato: <c>unidades</c> e <c>amr</c> são listas).</summary>
    private static Claim Lista(string tipo, IEnumerable<string> valores) =>
        new(tipo, JsonSerializer.Serialize(valores), JsonClaimValueTypes.JsonArray);

    /// <summary>Claims do contrato <c>docs/contratos/token.md</c>; <c>sessao_id</c> só interno (código e refresh token).</summary>
    private static ClaimsPrincipal Principal(DadosToken dados, ImmutableArray<string> escopos)
    {
        var identidade = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identidade.SetClaim(Claims.Subject, dados.AcessoId.ToString())
            .SetClaim("pessoa_id", dados.PessoaId.ToString())
            .SetClaim("tenant_id", dados.EmpresaId.ToString())
            .SetClaim(Claims.Name, dados.Nome)
            .SetClaim(Claims.PreferredUsername, dados.Usuario)
            .SetClaim("cargo", dados.Cargo)
            .SetClaim(SessaoLoginCookie.ClaimSessao, dados.SessaoId.ToString());
        if (dados.Unidades is null)
        {
            identidade.SetClaim("unidades", "*");
        }
        else
        {
            identidade.AddClaim(Lista("unidades", dados.Unidades.Select(u => u.ToString())));
        }

        identidade.AddClaim(Lista(Claims.AuthenticationMethodReference, dados.Amr));
        if (dados.Suporte is { } suporte)
        {
            // act (RFC 8693): quem está por trás do token de suporte (research R5).
            identidade.SetClaim(ClaimSuporte, suporte.SessaoSuporteId.ToString());
            identidade.AddClaim(new Claim("act", JsonSerializer.Serialize(new Dictionary<string, string>
            {
                [Claims.Subject] = suporte.StaffAcessoId.ToString(),
                [Claims.Name] = suporte.StaffNome,
                ["suporte_id"] = suporte.SessaoSuporteId.ToString(),
            }), JsonClaimValueTypes.Json));
            // O id token também não passa do fim da sessão de suporte (FR-011).
            identidade.SetIdentityTokenLifetime(dados.ValidadeAccessToken);
        }

        identidade.SetScopes(escopos);
        identidade.SetAudiences(dados.Audiencia);
        identidade.SetAccessTokenLifetime(dados.ValidadeAccessToken);
        if (dados.ValidadeRefreshToken > TimeSpan.Zero)
        {
            identidade.SetRefreshTokenLifetime(dados.ValidadeRefreshToken);
        }
        identidade.SetDestinations(claim => claim.Type switch
        {
            SessaoLoginCookie.ClaimSessao or ClaimSuporte => [],
            Claims.Subject or Claims.Name or Claims.PreferredUsername => [Destinations.AccessToken, Destinations.IdentityToken],
            _ => [Destinations.AccessToken],
        });
        return new ClaimsPrincipal(identidade);
    }
}

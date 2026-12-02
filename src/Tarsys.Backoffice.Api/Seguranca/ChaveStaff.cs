using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>Seção <c>Staff</c>: a chave provisória vem de secret de ambiente / User Secrets, nunca do repositório.</summary>
public sealed class StaffOpcoes
{
    public const int TamanhoMinimoChave = 32;

    public string? ChaveProvisoria { get; set; }
}

/// <summary>Seção <c>Cors</c>: origens liberadas (ex.: o front de homologação). Vazia = sem CORS.</summary>
public sealed class CorsOpcoes
{
    public const string Politica = "Fronts";

    public string[] Origens { get; set; } = [];
}

/// <summary>Nomes de esquema, política e claims do acesso do staff (research R7 e R8 da spec 002).</summary>
public static class AcessoStaff
{
    /// <summary>Esquema da API do staff: Bearer do OpenIddict quando há <c>Authorization: Bearer</c>; senão a chave provisória.</summary>
    public const string EsquemaComposto = "Staff";

    public const string ClienteStaff = "backoffice-web";
    public const string AudienciaBackoffice = "BACKOFFICE";

    public const string Esquema = "ChaveStaff";
    public const string Politica = "Staff";
    public const string Cabecalho = "X-Chave-Staff";
    public const string ClaimCargo = "cargo";
    public const string CargoStaff = "StaffTarsys";
    public const string NomeProvisorio = "staff (chave provisória)";

    /// <summary>Ambientes em que a chave provisória é aceita [Lucas, 01/12]. Production nunca.</summary>
    public static readonly string[] AmbientesPermitidos = ["Development", "Testes", "Staging"];
}

/// <summary>
/// API administrativa do staff (Art. II): sem filtro por empresa, toda ação auditada, exige o cargo StaffTarsys.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AdministrativeAccessAttribute : AuthorizeAttribute
{
    public AdministrativeAccessAttribute() => Policy = AcessoStaff.Politica;
}

/// <summary>
/// Autenticação provisória do staff até a 003: header <c>X-Chave-Staff</c>, aceito só em Development, Testes e
/// Staging, comparado em tempo constante; chave com menos de 32 caracteres desliga o esquema.
/// </summary>
public sealed class ChaveStaffHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptionsMonitor<StaffOpcoes> staff,
    IHostEnvironment ambiente) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var chave = staff.CurrentValue.ChaveProvisoria;
        if (!AcessoStaff.AmbientesPermitidos.Contains(ambiente.EnvironmentName, StringComparer.Ordinal)
            || string.IsNullOrEmpty(chave) || chave.Length < StaffOpcoes.TamanhoMinimoChave
            || !Request.Headers.TryGetValue(AcessoStaff.Cabecalho, out var recebida))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(recebida.ToString()), Encoding.UTF8.GetBytes(chave)))
        {
            return Task.FromResult(AuthenticateResult.Fail("Chave do staff inválida."));
        }

        _avisoChave(Logger, null);
        var identidade = new ClaimsIdentity(
            [new Claim("name", AcessoStaff.NomeProvisorio), new Claim(AcessoStaff.ClaimCargo, AcessoStaff.CargoStaff)],
            AcessoStaff.Esquema, "name", AcessoStaff.ClaimCargo);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidade), AcessoStaff.Esquema)));
    }

    // Spec 003 (FR-029): a chave vale fora de Production até a 005; cada uso fica no log, sem a chave.
    private static readonly Action<ILogger, Exception?> _avisoChave = LoggerMessage.Define(LogLevel.Warning, new EventId(3029, "ChaveStaffUsada"),
        "Chave provisória do staff usada: o painel deve passar a entrar pelo login (a chave sai na 005)");

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        EscreverAsync(StatusCodes.Status401Unauthorized, new Error(Error.Codigos.NaoAutorizado, "Acesso não autorizado."));

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        EscreverAsync(StatusCodes.Status403Forbidden, new Error(Error.Codigos.Proibido, "Sem permissão para esta ação."));

    private Task EscreverAsync(int status, Error erro)
    {
        Response.StatusCode = status;
        return Response.WriteAsJsonAsync(Problemas.Criar(Context, erro), (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json");
    }
}

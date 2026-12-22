using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>
/// T021 (spec 003): navegador + front de login + front do produto, em HTTPS de teste, com cookies, CSRF e PKCE
/// (fluxos 01 e 02 de <c>docs/front</c>).
/// </summary>
public sealed class ClienteOidc(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Mailpit mailpit)
{
    public ClienteOidc(BackofficeFactory factory)
        : this(factory, factory?.Mailpit ?? throw new ArgumentNullException(nameof(factory)))
    {
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public HttpClient Http { get; } = factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
    });

    public static string RedirectUri(string cliente) => cliente switch
    {
        "crm-web" => "https://crm.teste/callback",
        "bot-web" => "https://bot.teste/callback",
        "agro-web" => "https://agro.teste/callback",
        "backoffice-web" => "https://painel.teste/callback",
        _ => "https://conta.teste/callback",
    };

    public static string Escopo(string cliente) => cliente switch
    {
        "crm-web" => "crm",
        "bot-web" => "bot",
        "agro-web" => "agro",
        "backoffice-web" => "backoffice",
        _ => "backoffice.acessos backoffice.financeiro",
    };

    public sealed record Pkce(string Verificador, string Desafio);

    public static Pkce NovoPkce()
    {
        var verificador = Base64Url(RandomNumberGenerator.GetBytes(32));
        return new Pkce(verificador, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verificador))));
    }

    /// <summary>Authorize do front do produto; <paramref name="extras"/> vão na query (ex.: <c>suporte_sessao_id</c>, spec 006).</summary>
    public Task<HttpResponseMessage> AutorizarAsync(string cliente, Pkce pkce, string? redirectUri = null,
        IReadOnlyDictionary<string, string>? extras = null) =>
        Http.GetAsync("/connect/authorize?" + string.Join('&', [
            $"client_id={cliente}",
            "response_type=code",
            $"scope={Uri.EscapeDataString($"openid {Escopo(cliente)} offline_access")}",
            $"redirect_uri={Uri.EscapeDataString(redirectUri ?? RedirectUri(cliente))}",
            $"code_challenge={pkce.Desafio}",
            "code_challenge_method=S256",
            "state=estado-teste",
            .. (extras ?? new Dictionary<string, string>()).Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}")]), Ct);

    public async Task<string> CsrfAsync()
    {
        using var json = JsonDocument.Parse(await Http.GetStringAsync("/api/v1/autenticacao/sessao", Ct));
        return json.RootElement.GetProperty("csrf").GetString()!;
    }

    public async Task<HttpResponseMessage> PostAsync(string caminho, object? corpo = null, bool comCsrf = true)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Post, caminho) { Content = JsonContent.Create(corpo ?? new { }) };
        if (comCsrf)
        {
            pedido.Headers.Add("X-CSRF-TOKEN", await CsrfAsync());
        }

        return await Http.SendAsync(pedido, Ct);
    }

    public Task<HttpResponseMessage> EntrarAsync(string codigoEmpresa, string usuario, string senha) =>
        PostAsync("/api/v1/autenticacao/entrar", new { codigoEmpresa, usuario, senha });

    /// <summary>Código de autorização do <c>redirect_uri</c> (exige 302 para ele).</summary>
    public static string CodigoDe(HttpResponseMessage resposta)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        var destino = resposta.Headers.Location ?? throw new InvalidOperationException($"Sem redirecionamento ({resposta.StatusCode}).");
        return HttpUtility.ParseQueryString(destino.Query)["code"] ?? throw new InvalidOperationException($"Sem code em {destino}.");
    }

    public async Task<HttpResponseMessage> TrocarCodigoAsync(string cliente, string codigo, Pkce pkce) =>
        await Http.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = cliente,
            ["code"] = codigo,
            ["redirect_uri"] = RedirectUri(cliente),
            ["code_verifier"] = pkce.Verificador,
        }), Ct);

    public async Task<HttpResponseMessage> RenovarAsync(string cliente, string refreshToken) =>
        await Http.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = cliente,
            ["refresh_token"] = refreshToken,
        }), Ct);

    /// <summary>Fluxo completo de um colaborador sem etapas: authorize → entrar → authorize → token.</summary>
    public async Task<JsonDocument> LoginAsync(string cliente, Identidades.AcessoTeste acesso)
    {
        ArgumentNullException.ThrowIfNull(acesso);
        var pkce = NovoPkce();
        await AutorizarAsync(cliente, pkce);
        var entrar = await EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha);
        if (entrar.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException($"entrar: {entrar.StatusCode} {await entrar.Content.ReadAsStringAsync(Ct)}");
        }

        var codigo = CodigoDe(await AutorizarAsync(cliente, pkce));
        var token = await TrocarCodigoAsync(cliente, codigo, pkce);
        var texto = await token.Content.ReadAsStringAsync(Ct);
        return token.IsSuccessStatusCode ? JsonDocument.Parse(texto) : throw new InvalidOperationException($"token: {token.StatusCode} {texto}");
    }

    /// <summary>Fluxo de quem passa pelo código do e-mail (lido no Mailpit): authorize → entrar → código → authorize → token.</summary>
    public async Task<JsonDocument> LoginComCodigoAsync(string cliente, Identidades.AcessoTeste acesso)
    {
        ArgumentNullException.ThrowIfNull(acesso);
        var pkce = NovoPkce();
        await AutorizarAsync(cliente, pkce);
        (await EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha)).EnsureSuccessStatusCode();
        var mensagem = await mailpit.AguardarMensagemParaAsync($"{acesso.Usuario}@exemplo.test", "Seu código de acesso Tarsys",
            TimeSpan.FromSeconds(10), Ct) ?? throw new InvalidOperationException("O código não chegou.");
        var codigo = System.Text.RegularExpressions.Regex.Match(mensagem.GetProperty("Text").GetString()!, @"\b(\d{6})\b").Groups[1].Value;
        (await PostAsync("/api/v1/autenticacao/codigo", new { codigo })).EnsureSuccessStatusCode();
        var token = await TrocarCodigoAsync(cliente, CodigoDe(await AutorizarAsync(cliente, pkce)), pkce);
        var texto = await token.Content.ReadAsStringAsync(Ct);
        return token.IsSuccessStatusCode ? JsonDocument.Parse(texto) : throw new InvalidOperationException($"token: {token.StatusCode} {texto}");
    }

    /// <summary>Valida o access token como um produto faria: só com o JWKS publicado (SC-001).</summary>
    public async Task<TokenValidationResult> ValidarComJwksAsync(string accessToken, string audiencia)
    {
        var jwks = new JsonWebKeySet(await Http.GetStringAsync("/.well-known/jwks", Ct));
        return await new JsonWebTokenHandler().ValidateTokenAsync(accessToken, new TokenValidationParameters
        {
            ValidIssuer = BackofficeFactory.EmissorTeste,
            ValidAudience = audiencia,
            IssuerSigningKeys = jwks.GetSigningKeys(),
            ValidateLifetime = true,
        });
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

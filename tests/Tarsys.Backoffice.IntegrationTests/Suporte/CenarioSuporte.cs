using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>
/// T002 (spec 006, research R9): staff da TARSYS logado no painel (<c>backoffice-web</c>, com o código do e-mail) e o
/// mesmo navegador para o authorize do produto com <c>suporte_sessao_id</c>. <paramref name="host"/> é o servidor de teste
/// (o padrão, ou um com o <see cref="RelogioDeTeste"/>).
/// </summary>
public sealed class CenarioSuporte(BackofficeFactory factory, WebApplicationFactory<Program>? host = null)
{
    public const string Parametro = "suporte_sessao_id";
    public const string MotivoPadrao = "chamado 123: campanha parada";

    private readonly WebApplicationFactory<Program> _host = host ?? factory;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public Identidades Identidades { get; } = new(factory);

    /// <summary>Staff logado: o acesso, o navegador (cookie da sessão de login) e a API com o Bearer do painel.</summary>
    public sealed record StaffLogado(Identidades.AcessoTeste Acesso, ClienteOidc Navegador, HttpClient Api);

    /// <summary>Empresa do piloto com licença Trial do Bot e do CRM.</summary>
    public Task<Identidades.EmpresaTeste> PilotoAsync() => Identidades.EmpresaAsync("TARSYSBOT", "CRM");

    public async Task<StaffLogado> StaffAsync()
    {
        var acesso = await Identidades.AcessoAsync(Identidades.Tarsys, Cargo.StaffTarsys, produtos: ["BACKOFFICE"]);
        var navegador = new ClienteOidc(_host, factory.Mailpit);
        using var tokens = await navegador.LoginComCodigoAsync("backoffice-web", acesso);
        return new StaffLogado(acesso, navegador, ComToken(tokens.RootElement.GetProperty("access_token").GetString()!));
    }

    public HttpClient ComToken(string token)
    {
        var http = _host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    public HttpClient ComChave()
    {
        var http = _host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        http.DefaultRequestHeaders.Add("X-Chave-Staff", BackofficeFactory.ChaveStaffTeste);
        return http;
    }

    public static Task<HttpResponseMessage> AbrirAsync(HttpClient api, Guid empresaId, string produto = "TARSYSBOT", string motivo = MotivoPadrao)
    {
        ArgumentNullException.ThrowIfNull(api);
        return api.PostAsJsonAsync("/api/v1/suporte/sessoes", new { empresaId, produto, motivo }, Ct);
    }

    /// <summary>Abre e devolve o id (exige 201).</summary>
    public static async Task<Guid> AbrirIdAsync(HttpClient api, Guid empresaId, string produto = "TARSYSBOT")
    {
        var resposta = await AbrirAsync(api, empresaId, produto);
        if (resposta.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException($"abrir: {resposta.StatusCode} {await resposta.Content.ReadAsStringAsync(Ct)}");
        }

        using var json = await JsonAsync(resposta);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>Authorize do front do produto com o id da sessão de suporte (texto livre, para testar id malformado).</summary>
    public static Task<HttpResponseMessage> AutorizarAsync(ClienteOidc navegador, string cliente, string sessao, ClienteOidc.Pkce pkce)
    {
        ArgumentNullException.ThrowIfNull(navegador);
        return navegador.AutorizarAsync(cliente, pkce, extras: new Dictionary<string, string> { [Parametro] = sessao });
    }

    /// <summary>Entra no produto em modo suporte e devolve a resposta do token (exige o código no redirect).</summary>
    public static async Task<JsonDocument> EntrarNoProdutoAsync(ClienteOidc navegador, string cliente, Guid sessaoId)
    {
        ArgumentNullException.ThrowIfNull(navegador);
        var pkce = ClienteOidc.NovoPkce();
        var codigo = ClienteOidc.CodigoDe(await AutorizarAsync(navegador, cliente, sessaoId.ToString(), pkce));
        var token = await navegador.TrocarCodigoAsync(cliente, codigo, pkce);
        var texto = await token.Content.ReadAsStringAsync(Ct);
        return token.IsSuccessStatusCode ? JsonDocument.Parse(texto) : throw new InvalidOperationException($"token: {token.StatusCode} {texto}");
    }

    /// <summary>O <c>error</c> OAuth do redirect para o front do produto (ex.: <c>access_denied</c>), ou nulo se veio código.</summary>
    public static string? ErroOAuth(HttpResponseMessage resposta)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        var destino = resposta.Headers.Location;
        return destino is null ? $"sem redirecionamento ({(int)resposta.StatusCode})" : System.Web.HttpUtility.ParseQueryString(destino.Query)["error"];
    }

    public static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        return JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
    }

    public static async Task<string> CodigoAsync(HttpResponseMessage resposta)
    {
        using var json = await JsonAsync(resposta);
        return json.RootElement.GetProperty("code").GetString()!;
    }

    /// <summary>Payload do JWT (sem validar; a validação com o JWKS é do <see cref="ClienteOidc.ValidarComJwksAsync"/>).</summary>
    public static JsonElement Claims(string jwt)
    {
        ArgumentNullException.ThrowIfNull(jwt);
        var parte = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        parte = parte.PadRight(parte.Length + ((4 - (parte.Length % 4)) % 4), '=');
        using var json = JsonDocument.Parse(Convert.FromBase64String(parte));
        return json.RootElement.Clone();
    }
}

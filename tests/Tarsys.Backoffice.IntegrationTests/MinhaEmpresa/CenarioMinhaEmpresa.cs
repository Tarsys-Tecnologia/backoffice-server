using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;

/// <summary>
/// T001 (spec 005, research R10): empresas A e B, com os atores da área "Minha empresa" e os tokens do <c>conta-web</c>
/// emitidos pelo fluxo real (navegador + front de login + código do e-mail + PKCE).
/// </summary>
public sealed class CenarioMinhaEmpresa(BackofficeFactory factory)
{
    public const string Cliente = "conta-web";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public Identidades Identidades { get; } = new(factory);

    /// <summary>
    /// A: lojas A1 (<c>Loja1</c>) e A2 (<c>Loja2</c>), licença de CRM; Administrador, Gerente de A1 e colaboradores em A1,
    /// em A2 e nas duas. B: Administrador e um colaborador.
    /// </summary>
    public sealed record Base(
        Identidades.EmpresaTeste A,
        Identidades.EmpresaTeste B,
        Identidades.AcessoTeste AdminA,
        Identidades.AcessoTeste GerenteA1,
        Identidades.AcessoTeste ColabA1,
        Identidades.AcessoTeste ColabA2,
        Identidades.AcessoTeste ColabA1A2,
        Identidades.AcessoTeste AdminB,
        Identidades.AcessoTeste ColabB);

    public async Task<Base> MontarAsync()
    {
        var a = await Identidades.EmpresaAsync("CRM");
        var b = await Identidades.EmpresaAsync("CRM");
        return new Base(a, b,
            await Identidades.AcessoAsync(a, Cargo.Administrador, unidades: []),
            await Identidades.AcessoAsync(a, Cargo.Gerente, unidades: [a.Loja1]),
            await Identidades.AcessoAsync(a, unidades: [a.Loja1]),
            await Identidades.AcessoAsync(a, unidades: [a.Loja2]),
            await Identidades.AcessoAsync(a, unidades: [a.Loja1, a.Loja2]),
            await Identidades.AcessoAsync(b, Cargo.Administrador, unidades: []),
            await Identidades.AcessoAsync(b, unidades: [b.Loja1]));
    }

    /// <summary>Access token do <c>conta-web</c> para um Administrador ou Gerente (passa pelo código do e-mail).</summary>
    public async Task<string> TokenAsync(Identidades.AcessoTeste acesso)
    {
        using var tokens = await new ClienteOidc(factory).LoginComCodigoAsync(Cliente, acesso);
        return tokens.RootElement.GetProperty("access_token").GetString()!;
    }

    /// <summary>Cliente HTTP da API com o Bearer do <c>conta-web</c> de quem pede.</summary>
    public async Task<HttpClient> ClienteAsync(Identidades.AcessoTeste acesso) => ComToken(await TokenAsync(acesso));

    public HttpClient ComToken(string token)
    {
        var http = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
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

    /// <summary>Versão atual do acesso (para o <c>PUT</c>), lida no banco.</summary>
    public Task<string> VersaoAsync(Guid acessoId) =>
        factory.ConsultarAsync<string>($"select xmin::text from identidade.\"Acesso\" where \"Id\" = '{acessoId}'");
}

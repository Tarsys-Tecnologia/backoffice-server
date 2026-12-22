using System.Net.Http.Headers;
using System.Text.Json;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>Token de serviço da 003 e leitura da configuração (spec 004, US1), como o crm-api e o bot-api fazem.</summary>
internal static class ConfiguracaoApoio
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<string> TokenServicoAsync(BackofficeFactory factory, string cliente)
    {
        var segredo = cliente switch
        {
            "crm-api" => BackofficeFactory.SegredoCrmApiTeste,
            "agro-api" => BackofficeFactory.SegredoAgroApiTeste,
            _ => BackofficeFactory.SegredoBotApiTeste,
        };
        var resposta = await new ClienteOidc(factory).Http.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = cliente,
            ["client_secret"] = segredo,
            ["scope"] = "backoffice.configuracao",
        }), Ct);
        resposta.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("access_token").GetString()!;
    }

    public static async Task<HttpResponseMessage> LerAsync(BackofficeFactory factory, string? token, Guid tenantId, string? produto,
        params string[] ifNoneMatch)
    {
        var caminho = $"/api/v1/tenants/{tenantId}/configuracao" + (produto is null ? string.Empty : $"?produto={produto}");
        using var pedido = new HttpRequestMessage(HttpMethod.Get, caminho);
        if (token is not null)
        {
            pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (ifNoneMatch.Length > 0)
        {
            pedido.Headers.TryAddWithoutValidation("If-None-Match", string.Join(", ", ifNoneMatch));
        }

        return await factory.CreateClient().SendAsync(pedido, Ct);
    }

    public static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));

    public static string ETag(HttpResponseMessage resposta) =>
        resposta.Headers.ETag?.ToString() ?? throw new InvalidOperationException($"Sem ETag ({resposta.StatusCode}).");
}

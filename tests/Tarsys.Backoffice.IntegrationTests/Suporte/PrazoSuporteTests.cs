using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>
/// T020 (spec 006, US2; FR-011, FR-012, FR-016, FR-024; research R5): nenhum token de suporte passa do fim previsto; depois
/// dele, renovação <c>invalid_grant</c>, novo authorize <c>access_denied</c>, e nenhum <c>AcessoRevogado</c>.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class PrazoSuporteTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonDocument> RenovarAsync(ClienteOidc navegador, JsonDocument tokens)
    {
        var resposta = await navegador.RenovarAsync("bot-web", tokens.RootElement.GetProperty("refresh_token").GetString()!);
        var texto = await resposta.Content.ReadAsStringAsync(Ct);
        return resposta.IsSuccessStatusCode ? JsonDocument.Parse(texto) : throw new InvalidOperationException($"renovar: {resposta.StatusCode} {texto}");
    }

    private static TimeSpan Validade(string jwt)
    {
        var claims = CenarioSuporte.Claims(jwt);
        return TimeSpan.FromSeconds(claims.GetProperty("exp").GetInt64() - claims.GetProperty("iat").GetInt64());
    }

    [Fact]
    public async Task PertoDoFim_TokensNaoPassam_DepoisDoFim_RecusaSemEvento()
    {
        var relogio = new RelogioDeTeste();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(relogio)));
        var cenario = new CenarioSuporte(factory, host);
        var staff = await cenario.StaffAsync();
        var piloto = await cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        var tokens = await CenarioSuporte.EntrarNoProdutoAsync(staff.Navegador, "bot-web", sessaoId);

        // A cada renovação a sessão de login do staff conta atividade (ocioso de 30 min da sessão privilegiada).
        relogio.Adiantar(TimeSpan.FromMinutes(25));
        tokens = await RenovarAsync(staff.Navegador, tokens);
        relogio.Adiantar(TimeSpan.FromMinutes(29));
        tokens = await RenovarAsync(staff.Navegador, tokens);

        Validade(tokens.RootElement.GetProperty("access_token").GetString()!).Should().BeLessThanOrEqualTo(TimeSpan.FromMinutes(6),
            "a 6 min do fim, o access token não passa do fim previsto (FR-011)");
        if (tokens.RootElement.TryGetProperty("id_token", out var idToken))
        {
            Validade(idToken.GetString()!).Should().BeLessThanOrEqualTo(TimeSpan.FromMinutes(6), "o id token também não");
        }

        tokens.RootElement.GetProperty("expires_in").GetInt32().Should().BeLessThanOrEqualTo(360);

        relogio.Adiantar(TimeSpan.FromMinutes(7));
        var renovacao = await staff.Navegador.RenovarAsync("bot-web", tokens.RootElement.GetProperty("refresh_token").GetString()!);
        renovacao.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonNode.Parse(await renovacao.Content.ReadAsStringAsync(Ct))!["error"]!.GetValue<string>().Should().Be("invalid_grant");

        var novo = await CenarioSuporte.AutorizarAsync(staff.Navegador, "bot-web", sessaoId.ToString(), ClienteOidc.NovoPkce());
        CenarioSuporte.ErroOAuth(novo).Should().Be("access_denied");

        factory.Receptor.Recebidos.Where(r => r.Corpo.Contains("\"AcessoRevogado\"", StringComparison.Ordinal)
                                              && r.Corpo.Contains(staff.Acesso.Id.ToString(), StringComparison.Ordinal))
            .Should().BeEmpty("a sessão que vence no prazo não gera evento (FR-016)");
        tokens.Dispose();
    }
}

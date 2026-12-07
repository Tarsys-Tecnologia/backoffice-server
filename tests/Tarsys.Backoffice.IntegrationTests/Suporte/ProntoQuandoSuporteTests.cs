using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>
/// T032 (spec 006, FR-024, SC-001): o "Pronto quando" de ponta a ponta — staff com 2FA abre a sessão no Bot do piloto, o
/// <c>bot-web</c> entra com <c>suporte_sessao_id</c>, o token vale só com o JWKS com <c>tenant_id</c> e <c>act</c>; passado o
/// prazo, renovação <c>invalid_grant</c>, novo authorize <c>access_denied</c> e a sessão <c>Expirada</c> no registro.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProntoQuandoSuporteTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonDocument> RenovarAsync(ClienteOidc navegador, JsonDocument tokens)
    {
        var resposta = await navegador.RenovarAsync("bot-web", tokens.RootElement.GetProperty("refresh_token").GetString()!);
        var texto = await resposta.Content.ReadAsStringAsync(Ct);
        return resposta.IsSuccessStatusCode ? JsonDocument.Parse(texto) : throw new InvalidOperationException($"renovar: {resposta.StatusCode} {texto}");
    }

    [Fact]
    public async Task StaffEntraNoBotDoPiloto_EPassadoOPrazoTudoRecusa()
    {
        var relogio = new RelogioDeTeste();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(relogio)));
        var cenario = new CenarioSuporte(factory, host);
        var staff = await cenario.StaffAsync();
        var piloto = await cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);

        var tokens = await CenarioSuporte.EntrarNoProdutoAsync(staff.Navegador, "bot-web", sessaoId);
        var accessToken = tokens.RootElement.GetProperty("access_token").GetString()!;
        (await staff.Navegador.ValidarComJwksAsync(accessToken, "TARSYSBOT")).IsValid.Should().BeTrue("o produto valida só com o JWKS");
        var claims = CenarioSuporte.Claims(accessToken);
        claims.GetProperty("tenant_id").GetString().Should().Be(piloto.Id.ToString());
        claims.GetProperty("act").GetProperty("sub").GetString().Should().Be(staff.Acesso.Id.ToString());
        claims.GetProperty("amr").EnumerateArray().Select(a => a.GetString()).Should().Contain("otp", "o staff entrou com 2FA");

        // Renovações mantêm viva a sessão de login do staff (ocioso de 30 min) até depois do fim da sessão de suporte.
        relogio.Adiantar(TimeSpan.FromMinutes(25));
        tokens = await RenovarAsync(staff.Navegador, tokens);
        relogio.Adiantar(TimeSpan.FromMinutes(29));
        tokens = await RenovarAsync(staff.Navegador, tokens);
        relogio.Adiantar(TimeSpan.FromMinutes(7));

        var renovacao = await staff.Navegador.RenovarAsync("bot-web", tokens.RootElement.GetProperty("refresh_token").GetString()!);
        JsonNode.Parse(await renovacao.Content.ReadAsStringAsync(Ct))!["error"]!.GetValue<string>().Should().Be("invalid_grant");
        CenarioSuporte.ErroOAuth(await CenarioSuporte.AutorizarAsync(staff.Navegador, "bot-web", sessaoId.ToString(), ClienteOidc.NovoPkce()))
            .Should().Be("access_denied");

        // O token do painel (10 min) venceu no relógio adiantado; a consulta vai com a chave, que lê a mesma hora.
        var detalhe = await cenario.ComChave().GetAsync($"/api/v1/suporte/sessoes/{sessaoId}", Ct);
        detalhe.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await CenarioSuporte.JsonAsync(detalhe);
        json.RootElement.GetProperty("situacao").GetString().Should().Be("Expirada");
        tokens.Dispose();
    }
}

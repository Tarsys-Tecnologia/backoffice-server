using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>
/// T022 (spec 006, US2; FR-015; research R6): revogar o acesso do staff encerra as sessões de suporte ativas dele, com
/// <c>AcessoDoStaffRevogado</c> e um <c>AcessoRevogado</c> por sessão.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class StaffRevogadoTests(BackofficeFactory factory)
{
    private readonly CenarioSuporte _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Revogacoes => ["desativar", "senha-provisoria"];

    [Theory]
    [MemberData(nameof(Revogacoes))]
    public async Task DuasSessoesEmEmpresasDiferentes_AsDuasEncerram(string revogacao)
    {
        var staff = await _cenario.StaffAsync();
        var colega = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var outra = await _cenario.PilotoAsync();
        var noPiloto = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        var naOutra = await CenarioSuporte.AbrirIdAsync(staff.Api, outra.Id, "CRM");
        using var tokens = await CenarioSuporte.EntrarNoProdutoAsync(staff.Navegador, "bot-web", noPiloto);

        (await colega.Api.PostAsJsonAsync($"/api/v1/empresas/{Identidades.Tarsys.Id}/acessos/{staff.Acesso.Id}/{revogacao}", new { }, Ct))
            .IsSuccessStatusCode.Should().BeTrue();

        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"SessaoSuporte\" where \"Id\" in ('{noPiloto}', '{naOutra}') and \"EncerradaEm\" is not null " +
                "and \"MotivoEncerramento\" = 'AcessoDoStaffRevogado'"))
            .Should().Be(2);

        foreach (var (empresa, host) in new[] { (piloto.Id, BackofficeFactory.HostBot), (outra.Id, BackofficeFactory.HostCrm) })
        {
            var evento = await factory.Receptor.EsperarAsync(r =>
            {
                var corpo = JsonNode.Parse(r.Corpo);
                return r.Url.Host == host
                       && corpo?["eventType"]?.GetValue<string>() == "AcessoRevogado"
                       && corpo["tenantId"]?.GetValue<string>() == empresa.ToString()
                       && corpo["acessoId"]?.GetValue<string>() == staff.Acesso.Id.ToString();
            }, Ct);
            JsonNode.Parse(evento.Corpo)!["motivo"]!.GetValue<string>().Should().Be("SuporteEncerrado");
        }

        var renovacao = await staff.Navegador.RenovarAsync("bot-web", tokens.RootElement.GetProperty("refresh_token").GetString()!);
        renovacao.StatusCode.Should().Be(HttpStatusCode.BadRequest, "a renovação de suporte cai");
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>
/// T021 (spec 006, US2; FR-005, FR-014; research R6): qualquer staff encerra; a renovação cai e o produto da sessão recebe
/// <c>AcessoRevogado</c> com o motivo <c>SuporteEncerrado</c>; o resto do staff continua valendo.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class EncerrarSessaoSuporteTests(BackofficeFactory factory)
{
    private readonly CenarioSuporte _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<HttpResponseMessage> EncerrarAsync(HttpClient api, Guid id) =>
        api.PostAsJsonAsync($"/api/v1/suporte/sessoes/{id}/encerrar", new { }, Ct);

    [Fact]
    public async Task OutroStaffEncerra_RenovacaoCai_EventoSoParaOProdutoDaSessao()
    {
        var staff = await _cenario.StaffAsync();
        var colega = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        var noCrm = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id, "CRM");
        using var tokens = await CenarioSuporte.EntrarNoProdutoAsync(staff.Navegador, "bot-web", sessaoId);

        (await EncerrarAsync(colega.Api, sessaoId)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"SessaoSuporte\" where \"Id\" = '{sessaoId}' and \"EncerradaEm\" is not null " +
                $"and \"EncerradaPorAcessoId\" = '{colega.Acesso.Id}' and \"MotivoEncerramento\" = 'Manual'"))
            .Should().Be(1, "grava quando e quem encerrou (FR-005)");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"RegistroAutenticacao\" where \"SessaoSuporteId\" = '{sessaoId}' and \"Evento\" = 'SuporteEncerrado' " +
                $"and \"AcessoId\" = '{colega.Acesso.Id}' and \"EmpresaId\" = '{piloto.Id}'"))
            .Should().Be(1);
        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Identidade.SessaoSuporte' and \"EntidadeId\" = '{sessaoId}' " +
                $"and \"UsuarioId\" = '{colega.Acesso.Id}'"))
            .Should().Be(1, "o encerramento entra na auditoria com quem encerrou");

        var renovacao = await staff.Navegador.RenovarAsync("bot-web", tokens.RootElement.GetProperty("refresh_token").GetString()!);
        renovacao.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonNode.Parse(await renovacao.Content.ReadAsStringAsync(Ct))!["error"]!.GetValue<string>().Should().Be("invalid_grant");

        var evento = await factory.Receptor.EsperarAsync(r =>
        {
            var corpo = JsonNode.Parse(r.Corpo);
            return corpo?["eventType"]?.GetValue<string>() == "AcessoRevogado"
                   && corpo["tenantId"]?.GetValue<string>() == piloto.Id.ToString()
                   && corpo["acessoId"]?.GetValue<string>() == staff.Acesso.Id.ToString();
        }, Ct);
        evento.Url.Host.Should().Be(BackofficeFactory.HostBot, "só o produto da sessão é avisado");
        var dados = JsonNode.Parse(evento.Corpo)!;
        dados["motivo"]!.GetValue<string>().Should().Be("SuporteEncerrado");
        dados["revogadoEm"]!.GetValue<string>().Should().MatchRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$");
        ValidadorSchema.DoContrato("eventos/AcessoRevogado.v1.schema.json").Validar(evento.Corpo).Should().BeEmpty();

        (await staff.Api.GetAsync($"/api/v1/empresas/{piloto.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK,
            "a sessão do staff no painel continua (research R6)");
        using var crm = await CenarioSuporte.EntrarNoProdutoAsync(staff.Navegador, "crm-web", noCrm);
        crm.RootElement.GetProperty("access_token").GetString().Should().NotBeNullOrEmpty("a outra sessão de suporte continua");
        factory.Receptor.Recebidos.Count(r => r.Url.Host == BackofficeFactory.HostCrm && r.Corpo.Contains("\"AcessoRevogado\"", StringComparison.Ordinal)
                                              && r.Corpo.Contains(staff.Acesso.Id.ToString(), StringComparison.Ordinal))
            .Should().Be(0);
    }

    [Fact]
    public async Task EncerradaOuVencida_409_Inexistente_404_Chave_403()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);

        (await EncerrarAsync(_cenario.ComChave(), sessaoId)).StatusCode.Should().Be(HttpStatusCode.Forbidden, "a chave não identifica quem encerra");
        (await EncerrarAsync(staff.Api, sessaoId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var denovo = await EncerrarAsync(staff.Api, sessaoId);
        denovo.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CenarioSuporte.CodigoAsync(denovo)).Should().Be("CONFLITO");

        var vencida = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        await factory.ConsultarAsync<object>(
            $"update identidade.\"SessaoSuporte\" set \"FimPrevisto\" = now() - interval '1 minute' where \"Id\" = '{vencida}'");
        (await EncerrarAsync(staff.Api, vencida)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var inexistente = await EncerrarAsync(staff.Api, Guid.CreateVersion7());
        inexistente.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CenarioSuporte.CodigoAsync(inexistente)).Should().Be("NAO_ENCONTRADO");
    }
}

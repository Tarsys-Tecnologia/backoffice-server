using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Infrastructure.Email;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Outbox;

/// <summary>
/// T034 (spec 004, US6, cenários 1–4; FR-018, FR-019, research R10): o staff lista os itens <c>Falhou</c> da outbox (sem
/// corpo nem conteúdo) e os reenvia, um a um ou por destino, com o mesmo id e auditoria.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ReenvioTests(BackofficeFactory factory)
{
    private const string _marcador = "conteudo-privado-reenvio";
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Insere um item já <c>Falhou</c> (6 tentativas, último erro), como o worker deixa depois da última retentativa.</summary>
    private async Task<Guid> InserirFalhaAsync(string tipo, string destino, Guid? empresaId, string conteudo, string? eventType = "ExemploCriado",
        DateTimeOffset? criadoEm = null)
    {
        var id = Guid.CreateVersion7();
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync(Ct);
        await using var comando = new NpgsqlCommand("""
            insert into comum."OutboxMensagem"
              ("Id","Tipo","Destino","EventType","Versao","EmpresaId","Conteudo","CorrelationId","CriadoEm","Status","Tentativas",
               "ProximaTentativaEm","ProcessadoEm","UltimoErro")
            values (@id,@tipo,@destino,@eventType,@versao,@empresa,@conteudo,'corr-reenvio',@criado,'Falhou',6,@criado,@criado,'HTTP 400 do receptor')
            """, conexao);
        comando.Parameters.AddWithValue("id", id);
        comando.Parameters.AddWithValue("tipo", tipo);
        comando.Parameters.AddWithValue("destino", destino);
        comando.Parameters.AddWithValue("eventType", (object?)eventType ?? DBNull.Value);
        comando.Parameters.AddWithValue("versao", eventType is null ? DBNull.Value : 1);
        comando.Parameters.AddWithValue("empresa", (object?)empresaId ?? DBNull.Value);
        comando.Parameters.AddWithValue("conteudo", conteudo.Replace("{id}", id.ToString(), StringComparison.Ordinal));
        comando.Parameters.AddWithValue("criado", criadoEm ?? DateTimeOffset.UtcNow.AddHours(-2));
        await comando.ExecuteNonQueryAsync(Ct);
        return id;
    }

    private Task<Guid> FalhaWebhookAsync(string destino, Guid empresaId, DateTimeOffset? criadoEm = null) =>
        InserirFalhaAsync("Webhook", destino, empresaId,
            $$"""{"eventId":"{id}","eventType":"ExemploCriado","version":1,"tenantId":"{{empresaId}}","marcador":"{{_marcador}}"}""", criadoEm: criadoEm);

    private async Task<(string Status, int Tentativas)> LerAsync(Guid id)
    {
        var (status, tentativas, _) = await OutboxApoio.LerAsync(factory, id);
        return (status, tentativas);
    }

    private async Task<string> EsperarStatusAsync(Guid id, string esperado)
    {
        var fim = DateTimeOffset.UtcNow.AddSeconds(20);
        string status;
        do
        {
            status = (await LerAsync(id)).Status;
            if (status == esperado)
            {
                return status;
            }

            await Task.Delay(200, Ct);
        }
        while (DateTimeOffset.UtcNow < fim);

        return status;
    }

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));

    private static async Task<string> CodigoAsync(HttpResponseMessage resposta)
    {
        using var json = await JsonAsync(resposta);
        return json.RootElement.GetProperty("code").GetString()!;
    }

    [Fact]
    public async Task Listar_FiltraPorEmpresaDestinoETipo_PaginaMaisAntigasPrimeiro_SemCorpo()
    {
        var empresa = Guid.CreateVersion7();
        var agora = DateTimeOffset.UtcNow;
        var antiga = await FalhaWebhookAsync("CRM", empresa, agora.AddHours(-3));
        var nova = await FalhaWebhookAsync("CRM", empresa, agora.AddHours(-1));
        var doBot = await FalhaWebhookAsync("TARSYSBOT", empresa, agora.AddHours(-2));

        var resposta = await _staff.GetAsync($"/api/v1/outbox/falhas?empresaId={empresa}&destino=CRM&tipo=Webhook&pagina=1&tamanhoPagina=1", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        var corpo = await resposta.Content.ReadAsStringAsync(Ct);
        corpo.Should().NotContain(_marcador, "a lista nunca traz o corpo do evento nem o conteúdo do e-mail");
        using var json = JsonDocument.Parse(corpo);
        json.RootElement.GetProperty("total").GetInt32().Should().Be(2);
        json.RootElement.GetProperty("pagina").GetInt32().Should().Be(1);
        json.RootElement.GetProperty("tamanhoPagina").GetInt32().Should().Be(1);
        var item = json.RootElement.GetProperty("itens").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("id").GetGuid().Should().Be(antiga);
        item.GetProperty("tipo").GetString().Should().Be("Webhook");
        item.GetProperty("eventType").GetString().Should().Be("ExemploCriado");
        item.GetProperty("versao").GetInt32().Should().Be(1);
        item.GetProperty("destino").GetString().Should().Be("CRM");
        item.GetProperty("empresaId").GetGuid().Should().Be(empresa);
        item.GetProperty("tentativas").GetInt32().Should().Be(6);
        item.GetProperty("ultimoErro").GetString().Should().Be("HTTP 400 do receptor");
        item.TryGetProperty("conteudo", out _).Should().BeFalse();

        using var segunda = await JsonAsync(await _staff.GetAsync($"/api/v1/outbox/falhas?empresaId={empresa}&destino=CRM&pagina=2&tamanhoPagina=1", Ct));
        segunda.RootElement.GetProperty("itens")[0].GetProperty("id").GetGuid().Should().Be(nova);
        using var todas = await JsonAsync(await _staff.GetAsync($"/api/v1/outbox/falhas?empresaId={empresa}", Ct));
        todas.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(antiga, doBot, nova);
        using var emails = await JsonAsync(await _staff.GetAsync($"/api/v1/outbox/falhas?empresaId={empresa}&tipo=Email", Ct));
        emails.RootElement.GetProperty("total").GetInt32().Should().Be(0);
    }

    [Theory]
    [InlineData("tipo=Sms")]
    [InlineData("pagina=0")]
    [InlineData("tamanhoPagina=101")]
    public async Task Listar_FiltroForaDoContrato_400(string filtro)
    {
        var resposta = await _staff.GetAsync($"/api/v1/outbox/falhas?{filtro}", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoAsync(resposta)).Should().Be("VALIDACAO");
    }

    [Fact]
    public async Task ReenviarUm_VoltaAPendenteEEntregaComOMesmoId_Auditado()
    {
        var empresa = Guid.CreateVersion7();
        var id = await FalhaWebhookAsync("CRM", empresa);

        var resposta = await _staff.PostAsync($"/api/v1/outbox/{id}/reenviar", null, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, await resposta.Content.ReadAsStringAsync(Ct));
        var recebido = await factory.Receptor.EsperarAsync(r => r.Corpo.Contains(id.ToString(), StringComparison.Ordinal), Ct);
        recebido.Url.Host.Should().Be(BackofficeFactory.HostCrm);
        JsonDocument.Parse(recebido.Corpo).RootElement.GetProperty("eventId").GetGuid().Should().Be(id, "o receptor deduplica pelo eventId");
        (await EsperarStatusAsync(id, "Entregue")).Should().Be("Entregue");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Comum.Outbox' and \"EntidadeId\" = '{id}' and \"Acao\" = 'Reenviar'"))
            .Should().Be(1);
    }

    [Fact]
    public async Task ReenviarDestino_TodosOsFalhouDaqueleDestinoVoltam_RespondeQuantos()
    {
        var empresa = Guid.CreateVersion7();
        var primeiro = await FalhaWebhookAsync("TARSYSBOT", empresa);
        var segundo = await FalhaWebhookAsync("TARSYSBOT", empresa);
        var doCrm = await FalhaWebhookAsync("CRM", empresa);

        var resposta = await _staff.PostAsJsonAsync("/api/v1/outbox/reenviar", new { destino = "TARSYSBOT" }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await JsonAsync(resposta);
        json.RootElement.GetProperty("quantidade").GetInt32().Should().BeGreaterThanOrEqualTo(2);
        (await EsperarStatusAsync(primeiro, "Entregue")).Should().Be("Entregue");
        (await EsperarStatusAsync(segundo, "Entregue")).Should().Be("Entregue");
        (await LerAsync(doCrm)).Status.Should().Be("Falhou", "só o destino pedido volta");
        (await factory.ConsultarAsync<long>(
                "select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Comum.Outbox' and \"EntidadeId\" = 'TARSYSBOT' and \"Acao\" = 'ReenviarDestino'"))
            .Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task ReenviarDestino_SemItens_Zero_DestinoVazio400()
    {
        using var semItens = await JsonAsync(await _staff.PostAsJsonAsync("/api/v1/outbox/reenviar", new { destino = $"NADA{Guid.NewGuid():N}"[..20] }, Ct));
        var vazio = await _staff.PostAsJsonAsync("/api/v1/outbox/reenviar", new { destino = "" }, Ct);

        semItens.RootElement.GetProperty("quantidade").GetInt32().Should().Be(0);
        vazio.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReenviarUm_DestinoSemConfiguracao_FicaPendenteComTentativasZeradasEProximaImediata()
    {
        var id = await FalhaWebhookAsync($"PARADO{Guid.NewGuid():N}"[..20], Guid.CreateVersion7());

        (await _staff.PostAsync($"/api/v1/outbox/{id}/reenviar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var (status, tentativas, proxima) = await OutboxApoio.LerAsync(factory, id);
        status.Should().Be("Pendente");
        tentativas.Should().Be(0);
        proxima.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task ReenviarItemQueNaoEstaFalhou_422_Inexistente404()
    {
        var pendente = await OutboxApoio.InserirEventoAsync(factory, $"PARADO{Guid.NewGuid():N}"[..20], DateTimeOffset.UtcNow);

        var naoFalhou = await _staff.PostAsync($"/api/v1/outbox/{pendente}/reenviar", null, Ct);
        var inexistente = await _staff.PostAsync($"/api/v1/outbox/{Guid.CreateVersion7()}/reenviar", null, Ct);

        naoFalhou.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodigoAsync(naoFalhou)).Should().Be("REGRA_NEGOCIO");
        inexistente.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CodigoAsync(inexistente)).Should().Be("NAO_ENCONTRADO");
    }

    [Fact]
    public async Task EmailQueFalhou_Reenviado_ChegaAoMailpit()
    {
        var assunto = $"Reenvio {Guid.NewGuid():N}";
        var mensagem = new MensagemEmail([new DestinatarioEmail("reenvio@exemplo.test", "Pessoa")], assunto, "<p>Olá</p>", "Olá", "Teste");
        var cifrado = factory.Services.GetRequiredService<ICifra>().Proteger(JsonSerializer.Serialize(mensagem));
        var destino = factory.Services.GetRequiredService<IOptions<EmailOpcoes>>().Value.Destino;
        var id = await InserirFalhaAsync("Email", destino, null, cifrado, eventType: null);

        (await _staff.PostAsync($"/api/v1/outbox/{id}/reenviar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await factory.Mailpit.AguardarMensagemAsync(assunto, TimeSpan.FromSeconds(20), Ct)).Should().NotBeNull();
        (await EsperarStatusAsync(id, "Entregue")).Should().Be("Entregue");
    }

    [Fact]
    public async Task SemAcessoDoStaff_401()
    {
        var anonimo = factory.CreateClient();

        (await anonimo.GetAsync("/api/v1/outbox/falhas", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonimo.PostAsync($"/api/v1/outbox/{Guid.CreateVersion7()}/reenviar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonimo.PostAsJsonAsync("/api/v1/outbox/reenviar", new { destino = "CRM" }, Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

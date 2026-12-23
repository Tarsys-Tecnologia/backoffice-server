using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// T020 (spec 004, US2, cenários 1–4; FR-007 a FR-009): <c>TenantProvisionado</c> v2 ao registrar a licença, só para o
/// produto dela, e o reenvio do staff com os dados atuais.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProvisionamentoTests(BackofficeFactory factory)
{
    private static readonly ValidadorSchema _schema = ValidadorSchema.DoContrato("eventos/TenantProvisionado.v2.schema.json");
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Guid> EmpresaSemLicencaAsync()
    {
        var resposta = await _staff.PostAsJsonAsync("/api/v1/empresas", new
        {
            codigo = EmpresasTests.CodigoNovo(),
            nome = "Depósito Provisionado",
            fusoHorario = "America/Araguaina",
            unidades = new[] { new { nome = "Loja Centro" }, new { nome = "Loja Norte" } },
        }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<HttpResponseMessage> RegistrarAsync(Guid empresaId, string produto) =>
        await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/licencas", new
        {
            produto,
            plano = await factory.PlanoPadraoAsync(produto, "PILOTO"),
            status = "Trial",
            validaDe = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            validaAte = new DateTimeOffset(2027, 1, 31, 0, 0, 0, TimeSpan.Zero),
        }, Ct);

    private async Task<Guid> RegistrarIdAsync(Guid empresaId, string produto)
    {
        var resposta = await RegistrarAsync(empresaId, produto);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private Task<long> EventosAsync(Guid empresaId, string? destino = null) =>
        factory.ConsultarAsync<long>(
            $"select count(*) from comum.\"OutboxMensagem\" where \"EventType\" = 'TenantProvisionado' and \"EmpresaId\" = '{empresaId}'"
            + (destino is null ? string.Empty : $" and \"Destino\" = '{destino}'"));

    private Task<WebhookRecebido> ProvisionamentoRecebidoAsync(Guid empresaId, Func<JsonNode, bool>? filtro = null) =>
        factory.Receptor.EsperarAsync(r =>
        {
            var corpo = JsonNode.Parse(r.Corpo);
            return corpo?["eventType"]?.GetValue<string>() == "TenantProvisionado"
                   && corpo["tenantId"]?.GetValue<string>() == empresaId.ToString()
                   && (filtro is null || filtro(corpo));
        }, Ct);

    private Task<HttpResponseMessage> ReprovisionarAsync(Guid empresaId, string produto) =>
        _staff.PostAsync($"/api/v1/empresas/{empresaId}/produtos/{produto}/provisionar", null, Ct);

    private static async Task<string> CodigoAsync(HttpResponseMessage resposta)
    {
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("code").GetString()!;
    }

    [Fact]
    public async Task RegistrarLicencaDoCrm_ReceptorDoCrmRecebeV2AssinadoEValido_BotNaoRecebe()
    {
        var empresa = await EmpresaSemLicencaAsync();

        await RegistrarIdAsync(empresa, "CRM");

        (await EventosAsync(empresa, "CRM")).Should().Be(1);
        (await EventosAsync(empresa, "TARSYSBOT")).Should().Be(0);
        var recebido = await ProvisionamentoRecebidoAsync(empresa);
        recebido.Url.Host.Should().Be(BackofficeFactory.HostCrm);
        recebido.AssinaturaValida(BackofficeFactory.SegredoCrmTeste).Should().BeTrue();
        _schema.Validar(recebido.Corpo).Should().BeEmpty();
        var corpo = JsonNode.Parse(recebido.Corpo)!;
        corpo["version"]!.GetValue<int>().Should().Be(2);
        corpo["empresa"]!["fusoHorario"]!.GetValue<string>().Should().Be("America/Araguaina");
        corpo["licenca"]!["produto"]!.GetValue<string>().Should().Be("CRM");
        corpo["licenca"]!["status"]!.GetValue<string>().Should().Be("Trial");
        corpo["modulos"]!.AsArray().Select(m => m!.GetValue<string>()).Should().Contain("CRM.CORE").And.OnlyContain(m => m.StartsWith("CRM.", StringComparison.Ordinal));
        corpo["unidades"]!.AsArray().Select(u => u!["nome"]!.GetValue<string>()).Should().BeEquivalentTo("Loja Centro", "Loja Norte");
    }

    [Fact]
    public async Task RegistrarLicencaDoBot_SoODestinoDoBotRecebe()
    {
        var empresa = await EmpresaSemLicencaAsync();

        await RegistrarIdAsync(empresa, "TARSYSBOT");

        (await EventosAsync(empresa, "TARSYSBOT")).Should().Be(1);
        (await EventosAsync(empresa, "CRM")).Should().Be(0);
        var recebido = await ProvisionamentoRecebidoAsync(empresa);
        recebido.Url.Host.Should().Be(BackofficeFactory.HostBot);
        recebido.AssinaturaValida(BackofficeFactory.SegredoBotTeste).Should().BeTrue();
        _schema.Validar(recebido.Corpo).Should().BeEmpty();
        JsonNode.Parse(recebido.Corpo)!["modulos"]!.AsArray().Should().OnlyContain(m => m!.GetValue<string>().StartsWith("BOT.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RegistroRecusado_NaoGravaEvento()
    {
        var empresa = await EmpresaSemLicencaAsync();
        await RegistrarIdAsync(empresa, "CRM");

        var segunda = await RegistrarAsync(empresa, "CRM");

        segunda.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await EventosAsync(empresa)).Should().Be(1);
    }

    [Fact]
    public async Task Reprovisionar_202ComNovoEventId_DadosAtuais_Auditado()
    {
        var empresa = await EmpresaSemLicencaAsync();
        var licenca = await RegistrarIdAsync(empresa, "CRM");
        var primeiro = JsonNode.Parse((await ProvisionamentoRecebidoAsync(empresa)).Corpo)!["eventId"]!.GetValue<string>();
        (await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresa}/unidades", new { nome = "Loja Sul" }, Ct)).EnsureSuccessStatusCode();

        var resposta = await ReprovisionarAsync(empresa, "CRM");

        resposta.StatusCode.Should().Be(HttpStatusCode.Accepted);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        var eventId = json.RootElement.GetProperty("eventId").GetGuid();
        eventId.ToString().Should().NotBe(primeiro);
        var recebido = await ProvisionamentoRecebidoAsync(empresa, c => c["eventId"]?.GetValue<string>() == eventId.ToString());
        _schema.Validar(recebido.Corpo).Should().BeEmpty();
        JsonNode.Parse(recebido.Corpo)!["unidades"]!.AsArray().Select(u => u!["nome"]!.GetValue<string>()).Should().Contain("Loja Sul");
        (await EventosAsync(empresa, "CRM")).Should().Be(2);
        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"Acao\" = 'Reprovisionar' and \"EntidadeId\" = '{licenca}' and \"EmpresaId\" = '{empresa}' and \"Depois\"::text like '%{eventId}%'"))
            .Should().Be(1);
    }

    [Fact]
    public async Task Reprovisionar_SemLicencaTrialOuAtivaOuEmpresaDesativada_422ENadaGravado()
    {
        var semLicenca = await EmpresaSemLicencaAsync();
        var suspensa = await EmpresaSemLicencaAsync();
        (await _staff.PostAsync($"/api/v1/licencas/{await RegistrarIdAsync(suspensa, "TARSYSBOT")}/suspender", null, Ct)).EnsureSuccessStatusCode();
        var cancelada = await EmpresaSemLicencaAsync();
        (await _staff.PostAsync($"/api/v1/licencas/{await RegistrarIdAsync(cancelada, "TARSYSBOT")}/cancelar", null, Ct)).EnsureSuccessStatusCode();
        var desativada = await EmpresaSemLicencaAsync();
        await RegistrarIdAsync(desativada, "TARSYSBOT");
        await factory.ConsultarAsync<int>($"update gestao.\"Empresa\" set \"Status\" = 'Desativada' where \"Id\" = '{desativada}' returning 1");

        foreach (var empresa in new[] { semLicenca, suspensa, cancelada, desativada })
        {
            var antes = await EventosAsync(empresa);

            var resposta = await ReprovisionarAsync(empresa, "TARSYSBOT");

            resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await CodigoAsync(resposta)).Should().Be("REGRA_NEGOCIO");
            (await EventosAsync(empresa)).Should().Be(antes);
            (await factory.ConsultarAsync<long>(
                    $"select count(*) from comum.\"Auditoria\" a join gestao.\"Licenca\" l on a.\"EntidadeId\" = l.\"Id\"::text where l.\"EmpresaId\" = '{empresa}' and a.\"Acao\" = 'Reprovisionar'"))
                .Should().Be(0);
        }
    }

    [Fact]
    public async Task Reprovisionar_ProdutoDesconhecido400_EmpresaInexistente404()
    {
        var empresa = await EmpresaSemLicencaAsync();

        var desconhecido = await ReprovisionarAsync(empresa, "XPTO");
        var backoffice = await ReprovisionarAsync(empresa, "BACKOFFICE");
        var inexistente = await ReprovisionarAsync(Guid.CreateVersion7(), "CRM");

        desconhecido.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoAsync(desconhecido)).Should().Be("VALIDACAO");
        backoffice.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        inexistente.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CodigoAsync(inexistente)).Should().Be("NAO_ENCONTRADO");
    }

    [Fact]
    public async Task Reprovisionar_SemAcessoDoStaff_401()
    {
        var empresa = await EmpresaSemLicencaAsync();

        var resposta = await factory.CreateClient().PostAsync($"/api/v1/empresas/{empresa}/produtos/CRM/provisionar", null, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

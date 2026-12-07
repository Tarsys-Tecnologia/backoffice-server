using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Gestao;

/// <summary>US2 (spec 002): licenças por empresa e produto.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LicencasTests(BackofficeFactory factory)
{
    private static readonly DateTimeOffset _inicio = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly HttpClient _cliente = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<string> CodigoAsync(HttpResponseMessage resposta)
    {
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("code").GetString()!;
    }

    private async Task<Guid> NovaEmpresaAsync()
    {
        var resposta = await _cliente.PostAsJsonAsync("/api/v1/empresas", EmpresasTests.Corpo(EmpresasTests.CodigoNovo()), Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<HttpResponseMessage> RegistrarAsync(Guid empresaId, string produto, string status = "Trial", DateTimeOffset? validaAte = null) =>
        await _cliente.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/licencas",
            new { produto, plano = await factory.PlanoPadraoAsync(produto, "PILOTO"), status, validaDe = _inicio, validaAte = validaAte ?? _inicio.AddDays(61) }, Ct);

    private async Task<Guid> RegistrarIdAsync(Guid empresaId, string produto, string status = "Trial")
    {
        var resposta = await RegistrarAsync(empresaId, produto, status);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private Task<string> StatusAsync(Guid licencaId) =>
        factory.ConsultarAsync<string>($"select \"Status\" from gestao.\"Licenca\" where \"Id\" = '{licencaId}'");

    private Task<string> VersaoAsync(Guid licencaId) =>
        factory.ConsultarAsync<string>($"select xmin::text from gestao.\"Licenca\" where \"Id\" = '{licencaId}'");

    [Fact]
    public async Task Registrar_TrialNoCrmENoBot_201EAuditada()
    {
        var empresa = await NovaEmpresaAsync();

        var crm = await RegistrarAsync(empresa, "CRM");
        var bot = await RegistrarAsync(empresa, "TARSYSBOT");

        crm.StatusCode.Should().Be(HttpStatusCode.Created);
        bot.StatusCode.Should().Be(HttpStatusCode.Created);
        using var json = JsonDocument.Parse(await crm.Content.ReadAsStringAsync(Ct));
        var id = json.RootElement.GetProperty("id").GetGuid();
        (await StatusAsync(id)).Should().Be("Trial");
        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Licenca' and \"EntidadeId\" = '{id}'"))
            .Should().Be(1);
    }

    [Fact]
    public async Task Registrar_DatasComFusoDoBrasil_201EGuardaOMesmoInstanteEmUtc()
    {
        var empresa = await NovaEmpresaAsync();
        var inicio = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(-3));

        var resposta = await _cliente.PostAsJsonAsync($"/api/v1/empresas/{empresa}/licencas",
            new { produto = "CRM", plano = await factory.PlanoPadraoAsync("CRM", "PILOTO"), status = "Trial", validaDe = inicio, validaAte = inicio.AddDays(61) }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        var id = json.RootElement.GetProperty("id").GetGuid();
        (await factory.ConsultarAsync<DateTime>($"select \"ValidaDe\" at time zone 'UTC' from gestao.\"Licenca\" where \"Id\" = '{id}'"))
            .Should().Be(new DateTime(2026, 12, 1, 3, 0, 0));

        var versao = await VersaoAsync(id);
        (await _cliente.PutAsJsonAsync($"/api/v1/licencas/{id}", new { plano = "PILOTO", validaAte = inicio.AddDays(90), versao }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Registrar_SegundaVigenteNoMesmoProduto_409ConflitoEDepoisDeCancelarAceita()
    {
        var empresa = await NovaEmpresaAsync();
        var primeira = await RegistrarIdAsync(empresa, "CRM");

        var segunda = await RegistrarAsync(empresa, "CRM", "Ativa");
        segunda.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoAsync(segunda)).Should().Be("CONFLITO");

        (await _cliente.PostAsync($"/api/v1/licencas/{primeira}/cancelar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await RegistrarAsync(empresa, "CRM", "Ativa")).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Registrar_DuasSimultaneasNoMesmoProduto_UmaCriadaEUmConflito()
    {
        var empresa = await NovaEmpresaAsync();

        var respostas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RegistrarAsync(empresa, "TARSYSBOT")));

        respostas.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(4);
    }

    [Fact]
    public async Task Registrar_Backoffice_422RegraNegocio()
    {
        var resposta = await RegistrarAsync(await NovaEmpresaAsync(), "BACKOFFICE");

        resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodigoAsync(resposta)).Should().Be("REGRA_NEGOCIO");
    }

    [Fact]
    public async Task Registrar_ValidaAteAntesDeValidaDe_400Validacao()
    {
        var resposta = await RegistrarAsync(await NovaEmpresaAsync(), "CRM", validaAte: _inicio.AddDays(-1));

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoAsync(resposta)).Should().Be("VALIDACAO");
    }

    [Fact]
    public async Task Registrar_EmpresaInexistente_404()
    {
        var resposta = await RegistrarAsync(Guid.CreateVersion7(), "CRM");

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CodigoAsync(resposta)).Should().Be("NAO_ENCONTRADO");
    }

    [Fact]
    public async Task Acoes_AtivarSuspenderReativarCancelar_ETransicaoInvalida409()
    {
        var licenca = await RegistrarIdAsync(await NovaEmpresaAsync(), "CRM");

        foreach (var (acao, status) in new[] { ("ativar", "Ativa"), ("suspender", "Suspensa"), ("reativar", "Ativa"), ("cancelar", "Cancelada") })
        {
            (await _cliente.PostAsync($"/api/v1/licencas/{licenca}/{acao}", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await StatusAsync(licenca)).Should().Be(status);
        }

        var invalida = await _cliente.PostAsync($"/api/v1/licencas/{licenca}/reativar", null, Ct);
        invalida.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoAsync(invalida)).Should().Be("CONFLITO");
        (await _cliente.PostAsync($"/api/v1/licencas/{Guid.CreateVersion7()}/cancelar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _cliente.PostAsync($"/api/v1/licencas/{licenca}/apagar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Editar_ProrrogaComAVersaoAtualEVersaoDesatualizada409()
    {
        var licenca = await RegistrarIdAsync(await NovaEmpresaAsync(), "CRM");
        var versao = await VersaoAsync(licenca);
        var novoFim = _inicio.AddDays(120);

        var editada = await _cliente.PutAsJsonAsync($"/api/v1/licencas/{licenca}", new { plano = await factory.PlanoPadraoAsync("CRM", "PILOTO_ESTENDIDO"), validaAte = novoFim, versao }, Ct);

        editada.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await factory.ConsultarAsync<string>($"select \"Plano\" from gestao.\"Licenca\" where \"Id\" = '{licenca}'")).Should().Be("PILOTO_ESTENDIDO");

        var desatualizada = await _cliente.PutAsJsonAsync($"/api/v1/licencas/{licenca}", new { plano = await factory.PlanoPadraoAsync("CRM", "OUTRO"), validaAte = novoFim, versao }, Ct);
        desatualizada.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoAsync(desatualizada)).Should().Be("CONFLITO");
        (await factory.ConsultarAsync<string>($"select \"Plano\" from gestao.\"Licenca\" where \"Id\" = '{licenca}'")).Should().Be("PILOTO_ESTENDIDO");
    }
}

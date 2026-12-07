using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>
/// T015 (spec 007, US2 e parte da US6; FR-003, FR-007, FR-008, FR-010, FR-025, FR-026, R10, R11): licença com plano do
/// catálogo, sobrescrita de limites, configuração e provisionamento com o efetivo, eventos ao editar o plano.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LicencaComPlanoTests(BackofficeFactory factory)
{
    private static readonly ValidadorSchema _configuracao = ValidadorSchema.DoContrato("configuracao.v1.schema.json");
    private static readonly ValidadorSchema _provisionado = ValidadorSchema.DoContrato("eventos/TenantProvisionado.v2.schema.json");
    private static readonly string[] _botInicial = ["BOT.CORE", "BOT.AUTOMACOES"];
    private static readonly string[] _soCoreBot = ["BOT.CORE"];
    private static readonly string[] _soCoreCrm = ["CRM.CORE"];
    private readonly CenarioPlanos _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Staff => _cenario.Staff;

    private static Dictionary<string, int> Limites(params (string Chave, int Valor)[] itens) =>
        itens.ToDictionary(i => i.Chave, i => i.Valor);

    private Task<HttpResponseMessage> RegistrarAsync(Guid empresaId, string produto, string plano, object? limites = null) =>
        Staff.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/licencas", new
        {
            produto,
            plano,
            status = "Trial",
            validaDe = DateTimeOffset.UtcNow.AddDays(-1),
            validaAte = (DateTimeOffset?)null,
            limites,
        }, Ct);

    private Task<HttpResponseMessage> EditarLicencaAsync(Guid licencaId, string plano, string versao, object? limites = null) =>
        Staff.PutAsJsonAsync($"/api/v1/licencas/{licencaId}", new { plano, validaAte = (DateTimeOffset?)null, versao, limites }, Ct);

    private Task<HttpResponseMessage> EditarPlanoAsync(Guid id, string nome, string[] modulos, object limites, string versao) =>
        Staff.PutAsJsonAsync($"/api/v1/planos/{id}", new { nome, descricao = (string?)null, modulos, limites, versao }, Ct);

    [Fact]
    public async Task Registrar_ComPlanoDoCatalogo_LicencaLidaComPlanoELimites_ConfiguracaoEProvisionamentoComOEfetivo()
    {
        var plano = await _cenario.PlanoAsync("TARSYSBOT", _botInicial, Limites(("MaxUsuarios", 2), ("MaxInstancias", 1)));
        var empresa = await _cenario.Identidades.EmpresaAsync();

        var resposta = await RegistrarAsync(empresa.Id, "TARSYSBOT", plano.Codigo, Limites(("MaxUsuarios", 3)));

        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        var licenca = await _cenario.LicencaLidaAsync(empresa.Id, "TARSYSBOT");
        licenca.GetProperty("plano").GetString().Should().Be(plano.Codigo);
        licenca.GetProperty("planoId").GetGuid().Should().Be(plano.Id);
        licenca.GetProperty("planoNome").GetString().Should().Be("Plano de teste");
        licenca.GetProperty("limites").GetProperty("MaxUsuarios").GetInt32().Should().Be(3);
        licenca.GetProperty("limitesEfetivos").GetProperty("MaxUsuarios").GetInt32().Should().Be(3, "a sobrescrita vence");
        licenca.GetProperty("limitesEfetivos").GetProperty("MaxInstancias").GetInt32().Should().Be(1, "o resto vem do plano");

        using var configuracao = await _cenario.ConfiguracaoAsync(empresa.Id, "TARSYSBOT");
        _configuracao.Validar(configuracao.RootElement.GetRawText()).Should().BeEmpty();
        var raiz = configuracao.RootElement;
        raiz.GetProperty("licenca").GetProperty("plano").GetString().Should().Be(plano.Codigo);
        raiz.GetProperty("modulos").EnumerateArray().Select(m => m.GetString()).Should().Equal("BOT.AUTOMACOES", "BOT.CORE");
        raiz.GetProperty("limites").GetProperty("MaxUsuarios").GetInt32().Should().Be(3);
        raiz.GetProperty("limites").GetProperty("MaxInstancias").GetInt32().Should().Be(1);
        raiz.GetProperty("limites").EnumerateObject().Should().HaveCount(2);

        var corpo = await factory.ConsultarAsync<string>(
            $"select \"Conteudo\" from comum.\"OutboxMensagem\" where \"EventType\" = 'TenantProvisionado' and \"EmpresaId\" = '{empresa.Id}'");
        _provisionado.Validar(corpo).Should().BeEmpty();
        var evento = JsonNode.Parse(corpo)!;
        evento["modulos"]!.AsArray().Select(m => m!.GetValue<string>()).Should().Equal("BOT.AUTOMACOES", "BOT.CORE");
        evento["licenca"]!["plano"]!.GetValue<string>().Should().Be(plano.Codigo);
    }

    [Fact]
    public async Task Registrar_PlanoInexistenteOuDeOutroProduto400_Arquivado422()
    {
        var crm = await _cenario.PlanoAsync("CRM", _soCoreCrm);
        var arquivado = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        (await Staff.PostAsync($"/api/v1/planos/{arquivado.Id}/arquivar", null, Ct)).EnsureSuccessStatusCode();
        var empresa = await _cenario.Identidades.EmpresaAsync();

        var inexistente = await RegistrarAsync(empresa.Id, "TARSYSBOT", "NAO_EXISTE");
        var outroProduto = await RegistrarAsync(empresa.Id, "TARSYSBOT", crm.Codigo);
        var foraDoCatalogo = await RegistrarAsync(empresa.Id, "TARSYSBOT", arquivado.Codigo, Limites(("MaxPedidos", 1)));
        var doArquivado = await RegistrarAsync(empresa.Id, "TARSYSBOT", arquivado.Codigo);

        inexistente.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using (var json = await CenarioPlanos.JsonAsync(inexistente))
        {
            json.RootElement.GetProperty("errors").TryGetProperty("plano", out _).Should().BeTrue();
        }

        outroProduto.StatusCode.Should().Be(HttpStatusCode.BadRequest, "o código procurado é do produto da licença");
        foraDoCatalogo.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);
        doArquivado.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CenarioPlanos.CodigoErroAsync(doArquivado)).Should().Be("REGRA_NEGOCIO");
        (await factory.ConsultarAsync<long>($"select count(*) from gestao.\"Licenca\" where \"EmpresaId\" = '{empresa.Id}'")).Should().Be(0);
    }

    [Fact]
    public async Task Editar_TrocaPlanoESobrescrita_RemoveSobrescrita_MantemPlanoArquivado_RecusaOutroArquivado()
    {
        var plano = await _cenario.PlanoAsync("CRM", _soCoreCrm, Limites(("MaxUnidades", 5)));
        var outro = await _cenario.PlanoAsync("CRM", CenarioPlanos.ModulosCrm);
        var arquivado = await _cenario.PlanoAsync("CRM", _soCoreCrm);
        (await Staff.PostAsync($"/api/v1/planos/{arquivado.Id}/arquivar", null, Ct)).EnsureSuccessStatusCode();
        var empresa = await _cenario.EmpresaAsync(plano);
        var id = (await _cenario.LicencaLidaAsync(empresa.Id, "CRM")).GetProperty("id").GetGuid();
        string Versao(JsonElement l) => l.GetProperty("versao").GetString()!;

        (await EditarLicencaAsync(id, outro.Codigo, Versao(await _cenario.LicencaLidaAsync(empresa.Id, "CRM")), Limites(("MaxUsuarios", 4))))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var trocada = await _cenario.LicencaLidaAsync(empresa.Id, "CRM");
        trocada.GetProperty("planoId").GetGuid().Should().Be(outro.Id);
        trocada.GetProperty("limitesEfetivos").GetProperty("MaxUsuarios").GetInt32().Should().Be(4);
        trocada.GetProperty("limitesEfetivos").TryGetProperty("MaxUnidades", out _).Should().BeFalse("o plano novo não limita unidades");

        (await EditarLicencaAsync(id, outro.Codigo, Versao(trocada), new Dictionary<string, int>())).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var semSobrescrita = await _cenario.LicencaLidaAsync(empresa.Id, "CRM");
        semSobrescrita.GetProperty("limites").EnumerateObject().Should().BeEmpty();

        (await Staff.PostAsync($"/api/v1/planos/{outro.Id}/arquivar", null, Ct)).EnsureSuccessStatusCode();
        (await EditarLicencaAsync(id, outro.Codigo, Versao(semSobrescrita))).StatusCode
            .Should().Be(HttpStatusCode.NoContent, "manter o mesmo plano arquivado passa");
        var paraArquivado = await EditarLicencaAsync(id, arquivado.Codigo, Versao(await _cenario.LicencaLidaAsync(empresa.Id, "CRM")));
        paraArquivado.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var foraDoCatalogo = await EditarLicencaAsync(id, outro.Codigo, Versao(await _cenario.LicencaLidaAsync(empresa.Id, "CRM")),
            Limites(("MaxUsuarios", -1)));
        foraDoCatalogo.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task EditarPlano_ModulosOuLimites_AvisaAsEmpresasDoPlano_NaoACanceladaNemOutroPlano_RenomearNaoAvisa()
    {
        var plano = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        var outroPlano = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        var a = await _cenario.EmpresaAsync(plano);
        var b = await _cenario.EmpresaAsync(plano);
        var cancelada = await _cenario.EmpresaAsync(plano);
        var deOutroPlano = await _cenario.EmpresaAsync(outroPlano);
        var licencaCancelada = (await _cenario.LicencaLidaAsync(cancelada.Id, "TARSYSBOT")).GetProperty("id").GetGuid();
        (await Staff.PostAsync($"/api/v1/licencas/{licencaCancelada}/cancelar", null, Ct)).EnsureSuccessStatusCode();
        var antes = (A: await _cenario.EventosAsync(a.Id, "TARSYSBOT"), B: await _cenario.EventosAsync(b.Id, "TARSYSBOT"),
            C: await _cenario.EventosAsync(cancelada.Id, "TARSYSBOT"), O: await _cenario.EventosAsync(deOutroPlano.Id, "TARSYSBOT"));

        (await EditarPlanoAsync(plano.Id, "Renomeado", _soCoreBot, new Dictionary<string, int>(), await _cenario.VersaoPlanoAsync(plano.Id)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _cenario.EventosAsync(a.Id, "TARSYSBOT")).Should().Be(antes.A, "só o nome mudou");

        (await EditarPlanoAsync(plano.Id, "Renomeado", _botInicial, Limites(("MaxUsuarios", 5)), await _cenario.VersaoPlanoAsync(plano.Id)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await _cenario.EventosAsync(a.Id, "TARSYSBOT")).Should().Be(antes.A + 1);
        (await _cenario.EventosAsync(b.Id, "TARSYSBOT")).Should().Be(antes.B + 1);
        (await _cenario.EventosAsync(cancelada.Id, "TARSYSBOT")).Should().Be(antes.C, "licença cancelada não recebe");
        (await _cenario.EventosAsync(deOutroPlano.Id, "TARSYSBOT")).Should().Be(antes.O);
        (await _cenario.EventosAsync(a.Id, "CRM")).Should().Be(0);
        using var configuracao = await _cenario.ConfiguracaoAsync(a.Id, "TARSYSBOT");
        configuracao.RootElement.GetProperty("modulos").EnumerateArray().Select(m => m.GetString()).Should().Equal("BOT.AUTOMACOES", "BOT.CORE");
        configuracao.RootElement.GetProperty("limites").GetProperty("MaxUsuarios").GetInt32().Should().Be(5, "editar o plano vale na hora (Q3)");
    }
}

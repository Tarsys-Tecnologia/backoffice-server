using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// T026 (spec 004, US4, cenários 1–4; FR-010, FR-011): <c>ConfiguracaoTenantAlterada</c> v1 em toda mudança de empresa,
/// unidade ou licença, só para os produtos afetados, e nada quando a operação é recusada.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ConfiguracaoAlteradaTests(BackofficeFactory factory)
{
    private static readonly ValidadorSchema _schema = ValidadorSchema.DoContrato("eventos/ConfiguracaoTenantAlterada.v1.schema.json");
    private readonly Identidades _identidades = new(factory);
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<long> EventosAsync(Guid empresaId, string destino) =>
        factory.ConsultarAsync<long>(
            $"select count(*) from comum.\"OutboxMensagem\" where \"EventType\" = 'ConfiguracaoTenantAlterada' and \"EmpresaId\" = '{empresaId}' and \"Destino\" = '{destino}'");

    private async Task<(long Crm, long Bot)> ContagemAsync(Guid empresaId) =>
        (await EventosAsync(empresaId, "CRM"), await EventosAsync(empresaId, "TARSYSBOT"));

    private async Task<JsonDocument> DetalheAsync(Guid empresaId) =>
        JsonDocument.Parse(await _staff.GetStringAsync($"/api/v1/empresas/{empresaId}", Ct));

    private async Task<string> VersaoEmpresaAsync(Guid empresaId)
    {
        using var detalhe = await DetalheAsync(empresaId);
        return detalhe.RootElement.GetProperty("versao").GetString()!;
    }

    private async Task<(Guid Id, string Versao)> LicencaAsync(Guid empresaId, string produto)
    {
        using var detalhe = await DetalheAsync(empresaId);
        var licenca = detalhe.RootElement.GetProperty("licencas").EnumerateArray()
            .Single(l => l.GetProperty("produto").GetString() == produto && l.GetProperty("status").GetString() != "Cancelada");
        return (licenca.GetProperty("id").GetGuid(), licenca.GetProperty("versao").GetString()!);
    }

    private Task<HttpResponseMessage> EditarEmpresaAsync(Guid empresaId, string nome, string versao) =>
        _staff.PutAsJsonAsync($"/api/v1/empresas/{empresaId}", new { nome, versao }, Ct);

    [Fact]
    public async Task EditarEmpresa_UmEventoParaCadaProduto_RecebidoAssinadoEValido()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");

        (await EditarEmpresaAsync(empresa.Id, "Nome Novo", await VersaoEmpresaAsync(empresa.Id))).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await ContagemAsync(empresa.Id)).Should().Be((1, 1));
        var recebido = await factory.Receptor.EsperarAsync(r =>
        {
            var corpo = JsonNode.Parse(r.Corpo);
            return corpo?["eventType"]?.GetValue<string>() == "ConfiguracaoTenantAlterada"
                   && corpo["tenantId"]?.GetValue<string>() == empresa.Id.ToString()
                   && corpo["produto"]?.GetValue<string>() == "TARSYSBOT";
        }, Ct);
        recebido.Url.Host.Should().Be(BackofficeFactory.HostBot);
        recebido.AssinaturaValida(BackofficeFactory.SegredoBotTeste).Should().BeTrue();
        _schema.Validar(recebido.Corpo).Should().BeEmpty();
    }

    [Fact]
    public async Task Unidades_CriarRenomearDesativarReativar_CadaUmaGeraEventoParaCrmEBot()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var base_ = $"/api/v1/empresas/{empresa.Id}/unidades";

        (await _staff.PostAsJsonAsync(base_, new { nome = "Loja 3" }, Ct)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ContagemAsync(empresa.Id)).Should().Be((1, 1));
        (await _staff.PutAsJsonAsync($"{base_}/{empresa.Loja2}", new { nome = "Loja Dois" }, Ct)).EnsureSuccessStatusCode();
        (await ContagemAsync(empresa.Id)).Should().Be((2, 2));
        (await _staff.PostAsync($"{base_}/{empresa.Loja2}/desativar", null, Ct)).EnsureSuccessStatusCode();
        (await ContagemAsync(empresa.Id)).Should().Be((3, 3));
        (await _staff.PostAsync($"{base_}/{empresa.Loja2}/reativar", null, Ct)).EnsureSuccessStatusCode();
        (await ContagemAsync(empresa.Id)).Should().Be((4, 4));
    }

    [Fact]
    public async Task LicencaDoBot_EditarAtivarSuspenderReativarCancelar_SoOBotRecebe_InclusiveNoCancelamento()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var (licenca, versao) = await LicencaAsync(empresa.Id, "TARSYSBOT");

        (await _staff.PutAsJsonAsync($"/api/v1/licencas/{licenca}", new { plano = await factory.PlanoPadraoAsync("TARSYSBOT", "PLANO_NOVO"), validaAte = (DateTimeOffset?)null, versao }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ContagemAsync(empresa.Id)).Should().Be((0, 1));

        var esperado = 1;
        foreach (var acao in new[] { "ativar", "suspender", "reativar", "cancelar" })
        {
            (await _staff.PostAsync($"/api/v1/licencas/{licenca}/{acao}", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent, acao);
            (await ContagemAsync(empresa.Id)).Should().Be((0, ++esperado), acao);
        }
    }

    [Fact]
    public async Task EmpresaSoComLicencaCancelada_NaoRecebeMais()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var (licenca, _) = await LicencaAsync(empresa.Id, "CRM");
        (await _staff.PostAsync($"/api/v1/licencas/{licenca}/cancelar", null, Ct)).EnsureSuccessStatusCode();
        var depoisDoCancelamento = await EventosAsync(empresa.Id, "CRM");

        (await EditarEmpresaAsync(empresa.Id, "Depois do Cancelamento", await VersaoEmpresaAsync(empresa.Id))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresa.Id}/unidades", new { nome = "Loja 3" }, Ct)).EnsureSuccessStatusCode();

        depoisDoCancelamento.Should().Be(1, "o cancelamento avisa o produto");
        (await EventosAsync(empresa.Id, "CRM")).Should().Be(1);
    }

    [Fact]
    public async Task OperacaoRecusada_NenhumEvento()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var versao = await VersaoEmpresaAsync(empresa.Id);
        (await EditarEmpresaAsync(empresa.Id, "Primeira", versao)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var antes = await ContagemAsync(empresa.Id);
        var (licenca, _) = await LicencaAsync(empresa.Id, "TARSYSBOT");

        (await EditarEmpresaAsync(empresa.Id, "Versão Velha", versao)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await EditarEmpresaAsync(empresa.Id, "", await VersaoEmpresaAsync(empresa.Id))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _staff.PutAsJsonAsync($"/api/v1/empresas/{empresa.Id}/unidades/{empresa.Loja1}", new { nome = "" }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/unidades/{Guid.CreateVersion7()}/desativar", null, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _staff.PostAsync($"/api/v1/licencas/{licenca}/reativar", null, Ct))
            .IsSuccessStatusCode.Should().BeFalse("reativar uma licença em Trial é recusado");

        (await ContagemAsync(empresa.Id)).Should().Be(antes);
    }

    [Fact]
    public async Task RegistrarLicenca_NaoGeraConfiguracaoAlterada()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");

        (await ContagemAsync(empresa.Id)).Should().Be((0, 0), "o registro manda TenantProvisionado, não este evento");
    }
}

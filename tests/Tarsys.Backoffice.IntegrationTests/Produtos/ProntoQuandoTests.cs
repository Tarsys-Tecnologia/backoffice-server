using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;
using static Tarsys.Backoffice.IntegrationTests.Produtos.ConfiguracaoApoio;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// T039 (spec 004, FR-021, SC-001, research R13): o "Pronto quando" de ponta a ponta, com um receptor no formato do CRM.
/// Ele recebe <c>TenantProvisionado</c> v2, lê a configuração com o token do <c>crm-api</c>, recebe <c>AcessoRevogado</c>
/// ao desativar um acesso, e o validador de referência recusa o token com <c>iat &lt; revogadoEm</c> e aceita o emitido
/// depois que o acesso volta.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProntoQuandoTests(BackofficeFactory factory)
{
    private readonly Identidades _identidades = new(factory);
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<WebhookRecebido> NoCrmAsync(string eventType, Func<JsonNode, bool> filtro) =>
        factory.Receptor.EsperarAsync(r =>
        {
            var corpo = JsonNode.Parse(r.Corpo);
            return r.Url.Host == BackofficeFactory.HostCrm && corpo?["eventType"]?.GetValue<string>() == eventType && filtro(corpo);
        }, Ct);

    [Fact]
    public async Task ProvisionaLeConfiguracaoRevogaERecusaOTokenAntigo()
    {
        // 1. Empresa nova, licença do CRM → TenantProvisionado v2 assinado no receptor do CRM.
        var codigo = EmpresasTests.CodigoNovo();
        var criada = await _staff.PostAsJsonAsync("/api/v1/empresas",
            new { codigo, nome = "Pronto Quando", unidades = new[] { new { nome = "Loja 1" } } }, Ct);
        criada.StatusCode.Should().Be(HttpStatusCode.Created);
        Guid empresaId;
        using (var json = JsonDocument.Parse(await criada.Content.ReadAsStringAsync(Ct)))
        {
            empresaId = json.RootElement.GetProperty("id").GetGuid();
        }

        (await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/licencas",
            new { produto = "CRM", plano = await factory.PlanoPadraoAsync("CRM", "PILOTO"), status = "Trial", validaDe = DateTimeOffset.UtcNow.AddDays(-1), validaAte = (DateTimeOffset?)null }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        var provisionado = await NoCrmAsync("TenantProvisionado", c => c["tenantId"]?.GetValue<string>() == empresaId.ToString());
        provisionado.AssinaturaValida(BackofficeFactory.SegredoCrmTeste).Should().BeTrue();
        ValidadorSchema.DoContrato("eventos/TenantProvisionado.v2.schema.json").Validar(provisionado.Corpo).Should().BeEmpty();

        // 2. O crm-api lê a configuração com o token de serviço.
        var configuracao = await LerAsync(factory, await TokenServicoAsync(factory, "crm-api"), empresaId, "CRM");
        configuracao.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var json = await JsonAsync(configuracao))
        {
            json.RootElement.GetProperty("tenantId").GetGuid().Should().Be(empresaId);
            json.RootElement.GetProperty("empresa").GetProperty("ativa").GetBoolean().Should().BeTrue();
        }

        // 3. Uma pessoa entra no CRM; o validador de referência aceita o token.
        var loja = await factory.ConsultarAsync<Guid>($"select \"Id\" from gestao.\"Unidade\" where \"EmpresaId\" = '{empresaId}'");
        var empresa = new Identidades.EmpresaTeste(empresaId, codigo.ToUpperInvariant(), loja, loja);
        var acesso = await _identidades.AcessoAsync(empresa);
        var navegador = new ClienteOidc(factory);
        using var tokens = await navegador.LoginAsync("crm-web", acesso);
        var antigo = tokens.RootElement.GetProperty("access_token").GetString()!;
        var validador = new ValidadorTokenProduto(navegador, "CRM");
        (await validador.AceitaAsync(antigo)).Should().BeTrue();
        await Task.Delay(TimeSpan.FromMilliseconds(1100 - DateTimeOffset.UtcNow.Millisecond), Ct);

        // 4. O staff desativa o acesso → AcessoRevogado no receptor do CRM; o token de antes é recusado e o refresh não renova.
        (await _staff.PostAsync($"/api/v1/empresas/{empresaId}/acessos/{acesso.Id}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var revogado = await NoCrmAsync("AcessoRevogado", c => c["acessoId"]?.GetValue<string>() == acesso.Id.ToString());
        revogado.AssinaturaValida(BackofficeFactory.SegredoCrmTeste).Should().BeTrue();
        validador.Registrar(revogado);
        (await validador.AceitaAsync(antigo)).Should().BeFalse("iat < revogadoEm");
        (await navegador.RenovarAsync("crm-web", tokens.RootElement.GetProperty("refresh_token").GetString()!)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 5. Reativado, a pessoa entra de novo e o token novo é aceito.
        (await _staff.PostAsync($"/api/v1/empresas/{empresaId}/acessos/{acesso.Id}/reativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var depois = await new ClienteOidc(factory).LoginAsync("crm-web", acesso);
        (await validador.AceitaAsync(depois.RootElement.GetProperty("access_token").GetString()!)).Should().BeTrue("emitido depois da revogação");
    }
}

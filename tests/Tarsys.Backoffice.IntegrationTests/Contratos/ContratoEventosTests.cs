using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Produtos;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// T038 (spec 004, FR-020, SC-003): os corpos reais, como o produto recebe, valem pelos schemas de <c>docs/contratos/</c>:
/// a configuração (CRM e Bot, ativa e desativada) e os três eventos (capturados no receptor), para os dois produtos e em
/// cada variação (motivos do <c>AcessoRevogado</c>).
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoEventosTests(BackofficeFactory factory)
{
    private static readonly string[] _crmEBot = ["CRM", "TARSYSBOT"];
    private static readonly string[] _soCrm = ["CRM"];
    private readonly Identidades _identidades = new(factory);
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IReadOnlyList<string> Validar(string schema, string corpo) => ValidadorSchema.DoContrato(schema).Validar(corpo);

    private Task<WebhookRecebido> EventoAsync(string eventType, Guid empresaId, string produto, Func<JsonNode, bool>? filtro = null) =>
        factory.Receptor.EsperarAsync(r =>
        {
            var corpo = JsonNode.Parse(r.Corpo);
            return corpo?["eventType"]?.GetValue<string>() == eventType
                   && corpo["tenantId"]?.GetValue<string>() == empresaId.ToString()
                   && r.Url.Host == (produto == "CRM" ? BackofficeFactory.HostCrm : BackofficeFactory.HostBot)
                   && (filtro is null || filtro(corpo));
        }, Ct);

    private async Task<string> ConfiguracaoAsync(Guid empresaId, string produto)
    {
        var token = await ConfiguracaoApoio.TokenServicoAsync(factory, produto == "CRM" ? "crm-api" : "bot-api");
        var resposta = await ConfiguracaoApoio.LerAsync(factory, token, empresaId, produto);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return await resposta.Content.ReadAsStringAsync(Ct);
    }

    [Fact]
    public async Task Configuracao_CrmEBot_AtivaEDesativada_ValemPeloSchema()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");

        foreach (var produto in _crmEBot)
        {
            Validar("configuracao.v1.schema.json", await ConfiguracaoAsync(empresa.Id, produto)).Should().BeEmpty(produto);
        }

        (await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/desativar", null, Ct)).EnsureSuccessStatusCode();
        Validar("configuracao.v1.schema.json", await ConfiguracaoAsync(empresa.Id, "CRM")).Should().BeEmpty("desativada");
    }

    [Fact]
    public async Task TenantProvisionadoEConfiguracaoAlterada_CrmEBot_ValemPeloSchema()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        (await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresa.Id}/unidades", new { nome = "Loja 3" }, Ct)).EnsureSuccessStatusCode();

        foreach (var produto in _crmEBot)
        {
            var provisionado = await EventoAsync("TenantProvisionado", empresa.Id, produto);
            Validar("eventos/TenantProvisionado.v2.schema.json", provisionado.Corpo).Should().BeEmpty(produto);
            var alterada = await EventoAsync("ConfiguracaoTenantAlterada", empresa.Id, produto);
            Validar("eventos/ConfiguracaoTenantAlterada.v1.schema.json", alterada.Corpo).Should().BeEmpty(produto);
        }
    }

    [Fact]
    public async Task AcessoRevogado_CadaMotivo_ValePeloSchema()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var desativado = await _identidades.AcessoAsync(empresa, produtos: _crmEBot);
        var alterado = await _identidades.AcessoAsync(empresa, produtos: _crmEBot);
        var senha = await _identidades.AcessoAsync(empresa);
        var acessos = $"/api/v1/empresas/{empresa.Id}/acessos";

        (await _staff.PostAsync($"{acessos}/{desativado.Id}/desativar", null, Ct)).EnsureSuccessStatusCode();
        string versao;
        using (var detalhe = JsonDocument.Parse(await _staff.GetStringAsync($"{acessos}/{alterado.Id}", Ct)))
        {
            versao = detalhe.RootElement.GetProperty("versao").GetString()!;
        }

        (await _staff.PutAsJsonAsync($"{acessos}/{alterado.Id}",
            new { nome = "Pessoa Alterada", cargo = "Colaborador", unidades = new[] { empresa.Loja1 }, produtos = _soCrm, versao }, Ct)).EnsureSuccessStatusCode();
        (await _staff.PostAsync($"{acessos}/{senha.Id}/senha-provisoria", null, Ct)).EnsureSuccessStatusCode();

        foreach (var (acesso, motivo, produto) in new[]
                 {
                     (desativado, "Desativado", "CRM"), (desativado, "Desativado", "TARSYSBOT"), (alterado, "Alterado", "TARSYSBOT"),
                     (senha, "SenhaAlterada", "CRM"),
                 })
        {
            var recebido = await EventoAsync("AcessoRevogado", empresa.Id, produto, c => c["acessoId"]?.GetValue<string>() == acesso.Id.ToString());
            JsonNode.Parse(recebido.Corpo)!["motivo"]!.GetValue<string>().Should().Be(motivo);
            Validar("eventos/AcessoRevogado.v1.schema.json", recebido.Corpo).Should().BeEmpty($"{motivo} para {produto}");
        }
    }
}

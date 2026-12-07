using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;
using Tarsys.Backoffice.IntegrationTests.Produtos;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>
/// T001 (spec 007, research R13): cliente do staff, empresas com licença, planos do catálogo, contagem de
/// <c>ConfiguracaoTenantAlterada</c> por empresa e produto e leitura da configuração como o crm-api e o bot-api.
/// </summary>
public sealed class CenarioPlanos(BackofficeFactory factory)
{
    public static readonly string[] ModulosCrm = ["CRM.CORE", "CRM.FUNIL", "CRM.IMPORTACAO", "CRM.INTERACOES", "CRM.VENDA_RAPIDA"];

    public static readonly string[] ModulosBot = ["BOT.ATENDIMENTO", "BOT.AUTOMACOES", "BOT.CAMPANHAS", "BOT.CORE", "BOT.FLUXOS"];

    public HttpClient Staff { get; } = EmpresasTests.ClienteStaff(factory);

    public Identidades Identidades { get; } = new(factory);

    public CenarioMinhaEmpresa MinhaEmpresa { get; } = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Código de plano único por teste (o catálogo é compartilhado pela coleção).</summary>
    public static string CodigoNovo(string prefixo = "P") => $"{prefixo}_{Guid.NewGuid():N}"[..20].ToUpperInvariant();

    public static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));

    public static async Task<string> CodigoErroAsync(HttpResponseMessage resposta)
    {
        using var json = await JsonAsync(resposta);
        return json.RootElement.GetProperty("code").GetString()!;
    }

    public sealed record PlanoTeste(Guid Id, string Produto, string Codigo);

    public Task<HttpResponseMessage> PostarPlanoAsync(string produto, string codigo, string[] modulos, object? limites = null,
        string nome = "Plano de teste", string? descricao = null) =>
        Staff.PostAsJsonAsync("/api/v1/planos", new { produto, codigo, nome, descricao, modulos, limites }, Ct);

    /// <summary>Plano Ativo pela API do staff.</summary>
    public async Task<PlanoTeste> PlanoAsync(string produto, string[] modulos, object? limites = null, string? codigo = null)
    {
        codigo ??= CodigoNovo(produto == "CRM" ? "CRM" : "BOT");
        var resposta = await PostarPlanoAsync(produto, codigo, modulos, limites);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await JsonAsync(resposta);
        return new PlanoTeste(json.RootElement.GetProperty("id").GetGuid(), produto, codigo);
    }

    public async Task<JsonDocument> DetalhePlanoAsync(Guid id)
    {
        var resposta = await Staff.GetAsync($"/api/v1/planos/{id}", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        return await JsonAsync(resposta);
    }

    public async Task<string> VersaoPlanoAsync(Guid id)
    {
        using var json = await DetalhePlanoAsync(id);
        return json.RootElement.GetProperty("versao").GetString()!;
    }

    /// <summary>Registra a licença da empresa no produto com o plano do catálogo.</summary>
    public async Task<Guid> LicencaAsync(Guid empresaId, PlanoTeste plano, object? limites = null, string status = "Trial")
    {
        var resposta = await Staff.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/licencas", new
        {
            produto = plano.Produto,
            plano = plano.Codigo,
            status,
            validaDe = DateTimeOffset.UtcNow.AddDays(-1),
            validaAte = (DateTimeOffset?)null,
            limites,
        }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await JsonAsync(resposta);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>Empresa com duas lojas e licença nos planos dados (um por produto).</summary>
    public async Task<Identidades.EmpresaTeste> EmpresaAsync(params PlanoTeste[] planos)
    {
        var empresa = await Identidades.EmpresaAsync();
        foreach (var plano in planos)
        {
            await LicencaAsync(empresa.Id, plano);
        }

        return empresa;
    }

    /// <summary>A licença não cancelada da empresa no produto, como o staff lê.</summary>
    public async Task<JsonElement> LicencaLidaAsync(Guid empresaId, string produto)
    {
        using var json = JsonDocument.Parse(await Staff.GetStringAsync($"/api/v1/empresas/{empresaId}", Ct));
        return json.RootElement.GetProperty("licencas").EnumerateArray()
            .Single(l => l.GetProperty("produto").GetString() == produto && l.GetProperty("status").GetString() != "Cancelada")
            .Clone();
    }

    public Task<long> EventosAsync(Guid empresaId, string produto) =>
        factory.ConsultarAsync<long>(
            $"select count(*) from comum.\"OutboxMensagem\" where \"EventType\" = 'ConfiguracaoTenantAlterada' and \"EmpresaId\" = '{empresaId}' and \"Destino\" = '{produto}'");

    /// <summary>Configuração do produto lida com o token de serviço (200 esperado).</summary>
    public async Task<JsonDocument> ConfiguracaoAsync(Guid empresaId, string produto)
    {
        var token = await ConfiguracaoApoio.TokenServicoAsync(factory, produto == "CRM" ? "crm-api" : "bot-api");
        var resposta = await ConfiguracaoApoio.LerAsync(factory, token, empresaId, produto);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        return await JsonAsync(resposta);
    }
}

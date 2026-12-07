using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Domain.Gestao.Parametros;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;
using static Tarsys.Backoffice.IntegrationTests.Produtos.ConfiguracaoApoio;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// T017 (spec 004, US1, research R3, R5, R12): o que vai na configuração — licença, unidades, módulos, limites e
/// parâmetros do produto — e o ETag estável sem mudança.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ConfiguracaoConteudoTests(BackofficeFactory factory)
{
    private static readonly DateTimeOffset _inicio = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly Identidades _identidades = new(factory);
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonDocument> LerCrmAsync(Guid empresaId)
    {
        var resposta = await LerAsync(factory, await TokenServicoAsync(factory, "crm-api"), empresaId, "CRM");
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        return await JsonAsync(resposta);
    }

    private async Task<Guid> RegistrarLicencaAsync(Guid empresaId, string plano)
    {
        var resposta = await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/licencas",
            new { produto = "CRM", plano = await factory.PlanoPadraoAsync("CRM", plano), status = "Trial", validaDe = _inicio, validaAte = _inicio.AddDays(60) }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task SoLicencaCancelada_StatusCanceladaDaMaisRecente()
    {
        var empresa = await _identidades.EmpresaAsync();
        foreach (var plano in new[] { "ANTIGO", "RECENTE" })
        {
            var licenca = await RegistrarLicencaAsync(empresa.Id, plano);
            (await _staff.PostAsync($"/api/v1/licencas/{licenca}/cancelar", null, Ct)).EnsureSuccessStatusCode();
        }

        using var json = await LerCrmAsync(empresa.Id);

        var licencaJson = json.RootElement.GetProperty("licenca");
        licencaJson.GetProperty("status").GetString().Should().Be("Cancelada");
        licencaJson.GetProperty("plano").GetString().Should().Be("RECENTE");
        licencaJson.GetProperty("validaDe").GetDateTimeOffset().Should().Be(_inicio);
        licencaJson.GetProperty("validaAte").GetDateTimeOffset().Should().Be(_inicio.AddDays(60));
    }

    [Fact]
    public async Task LicencaVigente_VenceACancelada()
    {
        var empresa = await _identidades.EmpresaAsync();
        var cancelada = await RegistrarLicencaAsync(empresa.Id, "ANTIGO");
        (await _staff.PostAsync($"/api/v1/licencas/{cancelada}/cancelar", null, Ct)).EnsureSuccessStatusCode();
        await RegistrarLicencaAsync(empresa.Id, "ATUAL");

        using var json = await LerCrmAsync(empresa.Id);

        json.RootElement.GetProperty("licenca").GetProperty("plano").GetString().Should().Be("ATUAL");
        json.RootElement.GetProperty("licenca").GetProperty("status").GetString().Should().Be("Trial");
    }

    [Fact]
    public async Task EmpresaUnidadesModulosELimites()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        (await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/unidades/{empresa.Loja2}/desativar", null, Ct)).EnsureSuccessStatusCode();

        using var json = await LerCrmAsync(empresa.Id);
        var raiz = json.RootElement;

        raiz.GetProperty("empresa").GetProperty("codigo").GetString().Should().Be(empresa.Codigo);
        raiz.GetProperty("empresa").GetProperty("fusoHorario").GetString().Should().Be("America/Araguaina");
        raiz.GetProperty("empresa").GetProperty("ativa").GetBoolean().Should().BeTrue();
        raiz.GetProperty("unidades").EnumerateArray()
            .Select(u => (u.GetProperty("id").GetGuid(), u.GetProperty("nome").GetString(), u.GetProperty("ativa").GetBoolean()))
            .Should().Equal((empresa.Loja1, "Loja 1", true), (empresa.Loja2, "Loja 2", false));
        raiz.GetProperty("modulos").EnumerateArray().Select(m => m.GetString())
            .Should().Equal("CRM.CORE", "CRM.FUNIL", "CRM.IMPORTACAO", "CRM.INTERACOES", "CRM.VENDA_RAPIDA");
        raiz.GetProperty("limites").EnumerateObject().Should().BeEmpty();
    }

    [Fact]
    public async Task ParametroDeModuloDoProduto_ComValorDaEmpresaEEscopoTenant_AuthDeFora()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var chave = $"crm.teste{Guid.NewGuid():N}"[..20];
        await using (var escopo = factory.Services.CreateAsyncScope())
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<GestaoDbContext>();
            var definicao = ParametroDefinicao.Criar(Guid.CreateVersion7(), chave, TipoParametro.Int, "5", "CRM.FUNIL",
                [EscopoParametro.Sistema, EscopoParametro.Empresa], "Parâmetro de teste do CRM", 0, 100, somenteStaff: false);
            contexto.Add(definicao);
            contexto.Add(ParametroValor.Criar(definicao, EscopoParametro.Empresa, empresa.Id, "7", DateTimeOffset.UtcNow).Value);
            await contexto.SaveChangesAsync(Ct);
        }

        using var json = await LerCrmAsync(empresa.Id);
        var parametros = json.RootElement.GetProperty("parametros").EnumerateArray().ToList();

        var parametro = parametros.Should().ContainSingle(p => p.GetProperty("chave").GetString() == chave).Subject;
        parametro.GetProperty("valor").GetInt32().Should().Be(7);
        parametro.GetProperty("escoposPermitidos").EnumerateArray().Select(e => e.GetString()).Should().Equal("Sistema", "Tenant");
        parametros.Should().NotContain(p => p.GetProperty("chave").GetString()!.StartsWith("auth.", StringComparison.Ordinal));

        var outra = await _identidades.EmpresaAsync("CRM");
        using var padrao = await LerCrmAsync(outra.Id);
        padrao.RootElement.GetProperty("parametros").EnumerateArray()
            .Single(p => p.GetProperty("chave").GetString() == chave).GetProperty("valor").GetInt32().Should().Be(5, "sem valor da empresa vale o do sistema");
    }

    [Fact]
    public async Task DuasLeiturasSemMudanca_MesmoETag_GeradoEmNaoEntraNoETag()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var token = await TokenServicoAsync(factory, "crm-api");

        var primeira = await LerAsync(factory, token, empresa.Id, "CRM");
        await Task.Delay(1100, Ct);
        var segunda = await LerAsync(factory, token, empresa.Id, "CRM");

        ETag(segunda).Should().Be(ETag(primeira));
    }
}

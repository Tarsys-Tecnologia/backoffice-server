using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Identidade;

/// <summary>T009 (spec 003, research R11): o Identidade lê a Gestao só pela <see cref="IGestaoConsulta"/>.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class GestaoConsultaTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Consulta_EmpresaPorCodigoEmQualquerCaixa_UnidadesAtivasELicencaNaoCancelada()
    {
        var cliente = EmpresasTests.ClienteStaff(factory);
        var codigo = EmpresasTests.CodigoNovo();
        var criada = await cliente.PostAsJsonAsync("/api/v1/empresas",
            new { codigo, nome = "Consulta Gestao", unidades = new[] { new { nome = "Loja A" }, new { nome = "Loja B" } } }, Ct);
        using var json = JsonDocument.Parse(await criada.Content.ReadAsStringAsync(Ct));
        var empresaId = json.RootElement.GetProperty("id").GetGuid();
        var lojaB = await factory.ConsultarAsync<Guid>($"select \"Id\" from gestao.\"Unidade\" where \"EmpresaId\" = '{empresaId}' and \"Nome\" = 'Loja B'");
        (await cliente.PostAsync($"/api/v1/empresas/{empresaId}/unidades/{lojaB}/desativar", null, Ct)).EnsureSuccessStatusCode();
        var licencaCrm = await cliente.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/licencas",
            new { produto = "CRM", plano = await factory.PlanoPadraoAsync("CRM", "PILOTO"), status = "Trial", validaDe = DateTimeOffset.UtcNow, validaAte = (DateTimeOffset?)null }, Ct);
        using var jsonLicenca = JsonDocument.Parse(await licencaCrm.Content.ReadAsStringAsync(Ct));
        var licencaBot = await cliente.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/licencas",
            new { produto = "TARSYSBOT", plano = await factory.PlanoPadraoAsync("TARSYSBOT", "PILOTO"), status = "Ativa", validaDe = DateTimeOffset.UtcNow, validaAte = (DateTimeOffset?)null }, Ct);
        using var jsonBot = JsonDocument.Parse(await licencaBot.Content.ReadAsStringAsync(Ct));
        (await cliente.PostAsync($"/api/v1/licencas/{jsonBot.RootElement.GetProperty("id").GetGuid()}/cancelar", null, Ct)).EnsureSuccessStatusCode();

        await using var escopo = factory.Services.CreateAsyncScope();
        var consulta = escopo.ServiceProvider.GetRequiredService<IGestaoConsulta>();

        var empresa = await consulta.ObterEmpresaPorCodigoAsync($" {codigo.ToLowerInvariant()} ", Ct);
        empresa.Should().NotBeNull();
        empresa!.Id.Should().Be(empresaId);
        empresa.Codigo.Should().Be(codigo);
        empresa.Ativa.Should().BeTrue();
        (await consulta.ObterEmpresaAsync(empresaId, Ct))!.Nome.Should().Be("Consulta Gestao");
        (await consulta.ObterEmpresaPorCodigoAsync("NAOEXISTE", Ct)).Should().BeNull();

        var unidades = await consulta.UnidadesAtivasAsync(empresaId, Ct);
        unidades.Should().HaveCount(1).And.NotContain(lojaB);

        var licencas = await consulta.LicencasNaoCanceladasAsync(empresaId, Ct);
        licencas.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new LicencaConsulta("CRM", "Trial", null), o => o.Excluding(l => l.ValidaAte));
        (await consulta.LicencaNaoCanceladaAsync(empresaId, "TARSYSBOT", Ct)).Should().BeNull("a do Bot foi cancelada");
        (await consulta.LicencaNaoCanceladaAsync(empresaId, "CRM", Ct))!.Status.Should().Be("Trial");
        jsonLicenca.RootElement.GetProperty("id").GetGuid().Should().NotBeEmpty();
    }

    [Fact]
    public async Task Consulta_EmpresaTarsys_ExisteComIdFixo()
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        var consulta = escopo.ServiceProvider.GetRequiredService<IGestaoConsulta>();

        var tarsys = await consulta.ObterEmpresaPorCodigoAsync("tarsys", Ct);

        tarsys!.Id.Should().Be(IGestaoConsulta.IdEmpresaTarsys);
    }
}

using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Planos;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// "Pronto quando" da sessão por produto (spec 011): no mesmo login, o CRM segue o parâmetro (ocioso de 120 min) e o AGRO
/// segue o perfil do produto (ocioso de 7 dias para o colaborador).
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProntoQuandoSessaoTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MesmoLogin_CrmDozeHorasEAgroComOPerfil()
    {
        var relogio = new RelogioDeTeste();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(relogio)));
        var planos = new CenarioPlanos(factory);
        await ProdutoAgro.GarantirAsync(planos.Staff);

        try
        {
            (await planos.Staff.PutAsJsonAsync("/api/v1/produtos/AGRO/sessao",
                new { colaboradorOciosoMinutos = 10080, colaboradorMaximoHoras = 720 }, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            var planoCrm = await planos.PlanoAsync("CRM", CenarioPlanos.ModulosCrm);
            var planoAgro = await planos.PlanoAsync("AGRO", ["AGRO.CORE"], codigo: CenarioPlanos.CodigoNovo("AGRO"));
            var empresa = await planos.EmpresaAsync(planoCrm, planoAgro);
            var acesso = await planos.Identidades.AcessoAsync(empresa, produtos: ["CRM", "AGRO"]);

            var navegador = new ClienteOidc(host, factory.Mailpit);
            using var crm = await navegador.LoginAsync("crm-web", acesso);
            using var agro = await navegador.LoginAsync("agro-web", acesso);

            relogio.Adiantar(TimeSpan.FromHours(25));

            // A atividade do login é compartilhada: renova o CRM antes, pois a renovação do AGRO a atualizaria.
            (await navegador.RenovarAsync("crm-web", crm.RootElement.GetProperty("refresh_token").GetString()!))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest, "passou dos 120 min de ocioso do parâmetro");
            var renovado = await navegador.RenovarAsync("agro-web", agro.RootElement.GetProperty("refresh_token").GetString()!);
            renovado.StatusCode.Should().Be(HttpStatusCode.OK, await renovado.Content.ReadAsStringAsync(Ct));
        }
        finally
        {
            // O AGRO é compartilhado com outro teste: devolve o perfil ao estado vazio.
            await planos.Staff.PutAsJsonAsync("/api/v1/produtos/AGRO/sessao", new { }, Ct);
        }
    }
}

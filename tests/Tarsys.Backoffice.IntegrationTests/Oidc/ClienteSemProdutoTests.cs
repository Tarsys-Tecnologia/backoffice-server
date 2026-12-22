using System.Web;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Serilog.Events;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Oidc;

/// <summary>Task 7 (catálogo dinâmico): cliente de front sem <c>Produto</c> na configuração é avisado na subida e recusado no login.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ClienteSemProdutoTests(BackofficeFactory factory)
{
    private readonly Identidades _identidades = new(factory);

    private WebApplicationFactory<Program> SemProdutoNoCrm() =>
        factory.WithWebHostBuilder(b => b.UseSetting("Oidc:Clientes:crm-web:Produto", ""));

    [Fact]
    public async Task ClienteSemProduto_LogaErroNaSubida()
    {
        await using var host = SemProdutoNoCrm();
        using var _ = host.CreateClient();

        factory.Logs.Eventos.Should().Contain(e => e.Level == LogEventLevel.Error
            && e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("crm-web", StringComparison.Ordinal)
            && e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("sem Produto", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ClienteSemProduto_AuthorizeRecusado()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa);
        await using var host = SemProdutoNoCrm();
        var navegador = new ClienteOidc(host, factory.Mailpit);
        var pkce = ClienteOidc.NovoPkce();
        await navegador.AutorizarAsync("crm-web", pkce);
        (await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha)).EnsureSuccessStatusCode();

        var negado = await navegador.AutorizarAsync("crm-web", pkce);

        HttpUtility.ParseQueryString(negado.Headers.Location!.Query)["error"].Should().Be("access_denied");
    }
}

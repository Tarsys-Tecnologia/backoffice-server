using System.Net;
using System.Net.Http.Headers;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;

/// <summary>T005 (spec 005, FR-001, US3-4, research R2): só o token do <c>conta-web</c> entra na área "Minha empresa".</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class AutorizacaoMinhaEmpresaTests(BackofficeFactory factory)
{
    private readonly CenarioMinhaEmpresa _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Anonimo() =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    [Theory]
    [InlineData("/api/v1/empresa")]
    [InlineData("/api/v1/acessos")]
    public async Task SemToken_401NaoAutorizado(string rota)
    {
        var resposta = await Anonimo().GetAsync(rota, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await CenarioMinhaEmpresa.CodigoAsync(resposta)).Should().Be("NAO_AUTORIZADO");
    }

    [Fact]
    public async Task ChaveDoStaff_NaoEToken_401()
    {
        var resposta = await EmpresasTests.ClienteStaff(factory).GetAsync("/api/v1/acessos", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "a chave do staff não vale na área Minha empresa");
        (await CenarioMinhaEmpresa.CodigoAsync(resposta)).Should().Be("NAO_AUTORIZADO");
    }

    [Fact]
    public async Task TokenDeOutroCliente_403()
    {
        var empresa = await _cenario.Identidades.EmpresaAsync("CRM");
        var gerente = await _cenario.Identidades.AcessoAsync(empresa, Domain.Identidade.Acessos.Cargo.Gerente);
        using var tokens = await new ClienteOidc(factory).LoginComCodigoAsync("crm-web", gerente);

        var resposta = await _cenario.ComToken(tokens.RootElement.GetProperty("access_token").GetString()!).GetAsync("/api/v1/acessos", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CenarioMinhaEmpresa.CodigoAsync(resposta)).Should().Be("PROIBIDO");
    }

    [Fact]
    public async Task TokenInvalido_401()
    {
        var http = Anonimo();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "nao.e.um.token");

        (await http.GetAsync("/api/v1/acessos", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenDoContaWeb_NaoEntraNaApiDoStaff_EEntraNaMinhaEmpresa()
    {
        var empresa = await _cenario.Identidades.EmpresaAsync("CRM");
        var admin = await _cenario.Identidades.AcessoAsync(empresa, Domain.Identidade.Acessos.Cargo.Administrador, unidades: []);
        var http = await _cenario.ClienteAsync(admin);

        (await http.GetAsync($"/api/v1/empresas/{empresa.Id}/acessos", Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await http.GetAsync("/api/v1/acessos", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AdministradorDesativadoDepoisDoToken_403NoPedidoSeguinte()
    {
        var empresa = await _cenario.Identidades.EmpresaAsync("CRM");
        var admin = await _cenario.Identidades.AcessoAsync(empresa, Domain.Identidade.Acessos.Cargo.Administrador, unidades: []);
        await _cenario.Identidades.AcessoAsync(empresa, Domain.Identidade.Acessos.Cargo.Administrador, unidades: []);
        var http = await _cenario.ClienteAsync(admin);

        (await EmpresasTests.ClienteStaff(factory).PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{admin.Id}/desativar", null, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var resposta = await http.GetAsync("/api/v1/acessos", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, "o ator é relido do banco a cada pedido (FR-003)");
        (await CenarioMinhaEmpresa.CodigoAsync(resposta)).Should().Be("PROIBIDO");
    }
}

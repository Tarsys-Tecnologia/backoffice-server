using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Parametros.DefinirValorParametro;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Oidc;

/// <summary>US5 (spec 003, T056, SC-004): ocioso e máximo por cargo, com o relógio adiantado.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class SessaoTests(BackofficeFactory factory)
{
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private (Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Host, RelogioDeTeste Relogio) ComRelogio()
    {
        var relogio = new RelogioDeTeste();
        return (factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(relogio))), relogio);
    }

    private static async Task<(HttpStatusCode Status, string? Refresh)> RenovarAsync(ClienteOidc navegador, string refresh)
    {
        var resposta = await navegador.RenovarAsync("crm-web", refresh);
        if (resposta.StatusCode != HttpStatusCode.OK)
        {
            return (resposta.StatusCode, null);
        }

        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return (resposta.StatusCode, json.RootElement.GetProperty("refresh_token").GetString());
    }

    [Fact]
    public async Task Colaborador_ParadoAlemDoOcioso_RenovacaoRecusadaESessaoDeLoginTambem()
    {
        var (host, relogio) = ComRelogio();
        await using var _ = host;
        var acesso = await _identidades.AcessoAsync(await _identidades.EmpresaAsync("CRM"));
        var navegador = new ClienteOidc(host, factory.Mailpit);
        using var tokens = await navegador.LoginAsync("crm-web", acesso);
        var refresh = tokens.RootElement.GetProperty("refresh_token").GetString()!;

        relogio.Adiantar(TimeSpan.FromMinutes(119));
        var (status, novo) = await RenovarAsync(navegador, refresh);
        status.Should().Be(HttpStatusCode.OK, "dentro dos 120 min de ocioso do colaborador");

        relogio.Adiantar(TimeSpan.FromMinutes(121));
        (await RenovarAsync(navegador, novo!)).Status.Should().Be(HttpStatusCode.BadRequest);
        using var sessao = JsonDocument.Parse(await navegador.Http.GetStringAsync("/api/v1/autenticacao/sessao", Ct));
        sessao.RootElement.GetProperty("autenticado").GetBoolean().Should().BeFalse("a sessão de login segue o mesmo ocioso");
    }

    [Fact]
    public async Task Colaborador_RenovandoSemParar_CaiNoMaximoDoCargo()
    {
        var (host, relogio) = ComRelogio();
        await using var _ = host;
        var acesso = await _identidades.AcessoAsync(await _identidades.EmpresaAsync("CRM"));
        var navegador = new ClienteOidc(host, factory.Mailpit);
        using var tokens = await navegador.LoginAsync("crm-web", acesso);
        var refresh = tokens.RootElement.GetProperty("refresh_token").GetString()!;

        for (var i = 0; i < 7; i++)
        {
            relogio.Adiantar(TimeSpan.FromMinutes(100));
            var (status, novo) = await RenovarAsync(navegador, refresh);
            status.Should().Be(HttpStatusCode.OK, $"renovação {i + 1} dentro do turno");
            refresh = novo!;
        }

        relogio.Adiantar(TimeSpan.FromMinutes(100));
        (await RenovarAsync(navegador, refresh)).Status.Should().Be(HttpStatusCode.BadRequest, "passou das 12 h do turno");
    }

    [Fact]
    public async Task SobrescritaDoOciosoPelaEmpresa_ValeNoLoginSeguinte()
    {
        var (host, relogio) = ComRelogio();
        await using var _ = host;
        var empresa = await _identidades.EmpresaAsync("CRM");
        await using (var escopo = host.Services.CreateAsyncScope())
        {
            (await escopo.ServiceProvider.GetRequiredService<IDispatcher>()
                .Send(new DefinirValorParametroCommand("auth.sessao.colaborador.ociosoMinutos", empresa.Id, "5"), Ct)).IsSuccess.Should().BeTrue();
        }

        var acesso = await _identidades.AcessoAsync(empresa);
        var navegador = new ClienteOidc(host, factory.Mailpit);
        using var tokens = await navegador.LoginAsync("crm-web", acesso);

        relogio.Adiantar(TimeSpan.FromMinutes(6));

        (await RenovarAsync(navegador, tokens.RootElement.GetProperty("refresh_token").GetString()!)).Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Administrador_OciosoDe30Minutos()
    {
        var (host, relogio) = ComRelogio();
        await using var _ = host;
        var acesso = await _identidades.AcessoAsync(await _identidades.EmpresaAsync("CRM"), Cargo.Administrador);
        var navegador = new ClienteOidc(host, factory.Mailpit);
        using var tokens = await navegador.LoginComCodigoAsync("conta-web", acesso);

        relogio.Adiantar(TimeSpan.FromMinutes(31));
        var resposta = await navegador.RenovarAsync("conta-web", tokens.RootElement.GetProperty("refresh_token").GetString()!);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}

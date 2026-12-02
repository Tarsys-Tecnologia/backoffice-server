using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Identidade;

/// <summary>US7-1 (spec 003, T061, FR-025): bloqueio depois de erros seguidos de senha, com aviso por e-mail.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class BloqueioTests(BackofficeFactory factory)
{
    private const string _assuntoBloqueio = "Seu acesso Tarsys foi bloqueado por alguns minutos";
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private (Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Host, RelogioDeTeste Relogio) ComRelogio()
    {
        var relogio = new RelogioDeTeste();
        return (factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(relogio))), relogio);
    }

    private static async Task<string?> CodigoDoErroAsync(HttpResponseMessage resposta)
    {
        if (resposta.StatusCode == HttpStatusCode.OK)
        {
            return null;
        }

        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("code").GetString();
    }

    [Fact]
    public async Task CincoErrosSeguidos_BloqueiaMesmoComASenhaCerta_AvisaPorEmail_ELiberaDepoisDoTempo()
    {
        var (host, relogio) = ComRelogio();
        await using var _ = host;
        var acesso = await _identidades.AcessoAsync(await _identidades.EmpresaAsync("CRM"), Cargo.Colaborador, email: null,
            ajustar: (_, p) => p.Editar(p.Nome, $"{p.Nome.Split(' ')[1]}@exemplo.test", false));
        var navegador = new ClienteOidc(host, factory.Mailpit);

        for (var i = 0; i < 5; i++)
        {
            (await CodigoDoErroAsync(await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, "senha errada demais")))
                .Should().Be("CREDENCIAIS_INVALIDAS", $"erro {i + 1}");
        }

        (await CodigoDoErroAsync(await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha)))
            .Should().Be("CREDENCIAIS_INVALIDAS", "bloqueada, a senha certa recebe a mesma resposta");
        (await factory.Mailpit.AguardarMensagemParaAsync($"{acesso.Usuario}@exemplo.test", _assuntoBloqueio, TimeSpan.FromSeconds(15), Ct))
            .Should().NotBeNull("a pessoa com e-mail é avisada do bloqueio");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"RegistroAutenticacao\" where \"AcessoId\" = '{acesso.Id}' and \"Evento\" = 'Bloqueio'"))
            .Should().Be(1);
        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"RegistroAutenticacao\" where \"AcessoId\" = '{acesso.Id}' and \"Motivo\" = 'Bloqueada'"))
            .Should().Be(1, "a tentativa durante o bloqueio fica registrada com o motivo interno");

        relogio.Adiantar(TimeSpan.FromMinutes(14));
        (await CodigoDoErroAsync(await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha)))
            .Should().Be("CREDENCIAIS_INVALIDAS", "ainda dentro dos 15 min de auth.bloqueio.minutos");

        relogio.Adiantar(TimeSpan.FromMinutes(2));
        (await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AcertoNoMeio_ZeraOContador()
    {
        var acesso = await _identidades.AcessoAsync(await _identidades.EmpresaAsync("CRM"));
        var navegador = new ClienteOidc(factory);

        for (var i = 0; i < 4; i++)
        {
            await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, "senha errada demais");
        }

        (await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha)).StatusCode.Should().Be(HttpStatusCode.OK);
        for (var i = 0; i < 4; i++)
        {
            await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, "senha errada demais");
        }

        (await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha)).StatusCode
            .Should().Be(HttpStatusCode.OK, "o acerto zerou os erros: 4 + 4 não são 5 seguidos");
    }
}

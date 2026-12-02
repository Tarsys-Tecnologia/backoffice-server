using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Identidade;

/// <summary>US6 (spec 003, T070, FR-014, FR-024, FR-025, FR-027): esqueci a senha e redefinição pelo link.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed partial class RedefinicaoSenhaTests(BackofficeFactory factory)
{
    private const string _assunto = "Redefinição da sua senha Tarsys";
    private const string _senhaNova = "lua verde praia distante";
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [GeneratedRegex(@"https://login\.teste/redefinir-senha\?token=(\S+)")]
    private static partial Regex LinkRedefinir();

    /// <summary>Colaborador com e-mail confirmado e sem código no login.</summary>
    private async Task<Identidades.AcessoTeste> ComEmailConfirmadoAsync(bool confirmado = true) =>
        await _identidades.AcessoAsync(await _identidades.EmpresaAsync("CRM"), Cargo.Colaborador, email: null,
            ajustar: (_, p) =>
            {
                p.Editar(p.Nome, $"{p.Nome.Split(' ')[1]}@exemplo.test", false);
                if (confirmado)
                {
                    p.ConfirmarEmail();
                }
            });

    private static Task<HttpResponseMessage> PedirAsync(ClienteOidc navegador, Identidades.AcessoTeste acesso) =>
        navegador.PostAsync("/api/v1/autenticacao/esqueci-senha", new { codigoEmpresa = acesso.Codigo, usuario = acesso.Usuario });

    private async Task<string?> TokenDoEmailAsync(Identidades.AcessoTeste acesso, TimeSpan? espera = null)
    {
        var mensagem = await factory.Mailpit.AguardarMensagemParaAsync($"{acesso.Usuario}@exemplo.test", _assunto,
            espera ?? TimeSpan.FromSeconds(15), Ct);
        return mensagem is null
            ? null
            : Uri.UnescapeDataString(LinkRedefinir().Match(mensagem.Value.GetProperty("Text").GetString()!).Groups[1].Value);
    }

    private static Task<HttpResponseMessage> RedefinirAsync(ClienteOidc navegador, string token, string novaSenha = _senhaNova) =>
        navegador.PostAsync("/api/v1/autenticacao/redefinir-senha", new { token, novaSenha });

    private static async Task<string?> CodigoDoErroAsync(HttpResponseMessage resposta)
    {
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("code").GetString();
    }

    [Fact]
    public async Task ComEmailConfirmado_LinkTrocaASenha_DerrubaAsSessoes_ELinkNaoValeDeNovo()
    {
        var acesso = await ComEmailConfirmadoAsync();
        var produto = new ClienteOidc(factory);
        using var tokens = await produto.LoginAsync("crm-web", acesso);
        var refresh = tokens.RootElement.GetProperty("refresh_token").GetString()!;
        var navegador = new ClienteOidc(factory);

        (await PedirAsync(navegador, acesso)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var token = await TokenDoEmailAsync(acesso);
        token.Should().NotBeNullOrEmpty("o link chega por e-mail");
        (await RedefinirAsync(navegador, token!)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await produto.RenovarAsync("crm-web", refresh)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "redefinir derruba todas as sessões");
        (await new ClienteOidc(factory).EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha)).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized, "a senha antiga não vale mais");
        (await new ClienteOidc(factory).EntrarAsync(acesso.Codigo, acesso.Usuario, _senhaNova)).StatusCode.Should().Be(HttpStatusCode.OK);
        var deNovo = await RedefinirAsync(navegador, token!, "outra senha bem diferente");
        deNovo.StatusCode.Should().Be(HttpStatusCode.Gone);
        (await CodigoDoErroAsync(deNovo)).Should().Be("LINK_INVALIDO");

        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"RegistroAutenticacao\" where \"AcessoId\" = '{acesso.Id}' and \"Evento\" = 'SenhaRedefinida' and \"Ip\" is not null"))
            .Should().Be(1);
        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"RegistroAutenticacao\" where \"AcessoId\" = '{acesso.Id}' and \"Evento\" = 'SessaoRevogada' and \"Motivo\" = 'SenhaRedefinida'"))
            .Should().Be(1);
        var registro = await factory.ConsultarAsync<string>(
            $"select string_agg(r::text, ' ') from identidade.\"RegistroAutenticacao\" r where \"AcessoId\" = '{acesso.Id}'");
        registro.Should().NotContain(token!).And.NotContain(_senhaNova);
        factory.Logs.TextoCompleto().Should().NotContain(token!).And.NotContain(_senhaNova);
    }

    [Fact]
    public async Task InexistenteSemEmailOuNaoConfirmado_Mesmo202_SemEmail()
    {
        var navegador = new ClienteOidc(factory);
        var semEmail = await _identidades.AcessoAsync(await _identidades.EmpresaAsync("CRM"));
        var naoConfirmado = await ComEmailConfirmadoAsync(confirmado: false);

        (await navegador.PostAsync("/api/v1/autenticacao/esqueci-senha", new { codigoEmpresa = "ZZZNAOEXISTE", usuario = "joana" }))
            .StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await navegador.PostAsync("/api/v1/autenticacao/esqueci-senha", new { codigoEmpresa = semEmail.Codigo, usuario = "naoexiste" }))
            .StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await PedirAsync(navegador, semEmail)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await PedirAsync(navegador, naoConfirmado)).StatusCode.Should().Be(HttpStatusCode.Accepted);

        (await TokenDoEmailAsync(naoConfirmado, TimeSpan.FromSeconds(4))).Should().BeNull("e-mail não confirmado não recebe link");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"TokenUsoUnico\" where \"AcessoId\" in ('{semEmail.Id}', '{naoConfirmado.Id}')"))
            .Should().Be(0);
    }

    [Fact]
    public async Task LinkVencido_410()
    {
        var relogio = new RelogioDeTeste();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(relogio)));
        var acesso = await ComEmailConfirmadoAsync();
        var navegador = new ClienteOidc(host, factory.Mailpit);
        await PedirAsync(navegador, acesso);
        var token = await TokenDoEmailAsync(acesso);

        relogio.Adiantar(TimeSpan.FromMinutes(61));
        var resposta = await RedefinirAsync(navegador, token!);

        resposta.StatusCode.Should().Be(HttpStatusCode.Gone, "o link vale 1 h");
    }

    [Fact]
    public async Task LinkNovo_InvalidaOAnterior()
    {
        var acesso = await ComEmailConfirmadoAsync();
        var navegador = new ClienteOidc(factory);
        await PedirAsync(navegador, acesso);
        var primeiro = await TokenDoEmailAsync(acesso);
        primeiro.Should().NotBeNull("o primeiro link chega");
        await PedirAsync(navegador, acesso);
        string? segundo = null;
        for (var i = 0; i < 40 && (segundo is null || segundo == primeiro); i++)
        {
            await Task.Delay(250, Ct);
            segundo = await TokenDoEmailAsync(acesso, TimeSpan.FromSeconds(1));
        }

        (await RedefinirAsync(navegador, primeiro!)).StatusCode.Should().Be(HttpStatusCode.Gone);
        (await RedefinirAsync(navegador, segundo!)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Bloqueada_RecebeOLink_ERedefinirDesbloqueia()
    {
        var acesso = await ComEmailConfirmadoAsync();
        var navegador = new ClienteOidc(factory);
        for (var i = 0; i < 5; i++)
        {
            await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, "senha errada demais");
        }

        (await PedirAsync(navegador, acesso)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await RedefinirAsync(navegador, (await TokenDoEmailAsync(acesso))!)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await new ClienteOidc(factory).EntrarAsync(acesso.Codigo, acesso.Usuario, _senhaNova)).StatusCode
            .Should().Be(HttpStatusCode.OK, "redefinir desbloqueia");
    }

    [Fact]
    public async Task SenhaFraca_400_ELinkContinuaValendo()
    {
        var acesso = await ComEmailConfirmadoAsync();
        var navegador = new ClienteOidc(factory);
        await PedirAsync(navegador, acesso);
        var token = await TokenDoEmailAsync(acesso);

        var fraca = await RedefinirAsync(navegador, token!, "123456789");
        fraca.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoDoErroAsync(fraca)).Should().Be("VALIDACAO");
        (await RedefinirAsync(navegador, token!)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task FormatoInvalido_400Validacao()
    {
        var resposta = await new ClienteOidc(factory).PostAsync("/api/v1/autenticacao/esqueci-senha", new { codigoEmpresa = "a b", usuario = "" });

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoDoErroAsync(resposta)).Should().Be("VALIDACAO");
    }
}

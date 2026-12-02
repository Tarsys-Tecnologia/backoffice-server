using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.IdentityModel.JsonWebTokens;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Identidade;

/// <summary>US2 (spec 003, T035, SC-002): cargos privilegiados passam pelo código do e-mail.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed partial class CodigoEmailTests(BackofficeFactory factory)
{
    private const string _assunto = "Seu código de acesso Tarsys";
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [GeneratedRegex(@"\b(\d{6})\b")]
    private static partial Regex SeisDigitos();

    private async Task<string> CodigoDoEmailAsync(string usuario)
    {
        var mensagem = await factory.Mailpit.AguardarMensagemParaAsync($"{usuario}@exemplo.test", _assunto, TimeSpan.FromSeconds(10), Ct);
        mensagem.Should().NotBeNull("o código vai por e-mail na hora");
        var texto = mensagem!.Value.GetProperty("Text").GetString()!;
        mensagem.Value.GetProperty("Subject").GetString().Should().NotMatchRegex(@"\d{6}", "o código nunca vai no assunto");
        return SeisDigitos().Match(texto).Groups[1].Value;
    }

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));

    [Fact]
    public async Task Administrador_SoRecebeTokenDepoisDoCodigo_ComAmrPwdOtp()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, Cargo.Administrador);
        var navegador = new ClienteOidc(factory);
        var pkce = ClienteOidc.NovoPkce();
        await navegador.AutorizarAsync("conta-web", pkce);

        var entrar = await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha);
        using (var etapa = await JsonAsync(entrar))
        {
            etapa.RootElement.GetProperty("etapa").GetString().Should().Be("CodigoEmail");
            etapa.RootElement.GetProperty("emailMascarado").GetString().Should().Be($"{acesso.Usuario[0]}•••@exemplo.test");
        }

        (await navegador.AutorizarAsync("conta-web", pkce)).Headers.Location!.GetLeftPart(UriPartial.Path)
            .Should().Be(BackofficeFactory.UrlFrontLogin, "sem o código não sai token");
        using (var sessao = JsonDocument.Parse(await navegador.Http.GetStringAsync("/api/v1/autenticacao/sessao", Ct)))
        {
            sessao.RootElement.GetProperty("etapa").GetString().Should().Be("CodigoEmail");
            sessao.RootElement.GetProperty("emailMascarado").GetString().Should().EndWith("@exemplo.test");
        }

        var codigo = await CodigoDoEmailAsync(acesso.Usuario);
        var confirmado = await navegador.PostAsync("/api/v1/autenticacao/codigo", new { codigo });
        confirmado.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var etapa = await JsonAsync(confirmado))
        {
            etapa.RootElement.GetProperty("etapa").GetString().Should().Be("Concluido");
        }

        var autorizado = await navegador.AutorizarAsync("conta-web", pkce);
        var token = await navegador.TrocarCodigoAsync("conta-web", ClienteOidc.CodigoDe(autorizado), pkce);
        using var tokens = await JsonAsync(token);
        var validacao = await navegador.ValidarComJwksAsync(tokens.RootElement.GetProperty("access_token").GetString()!, "BACKOFFICE");
        validacao.IsValid.Should().BeTrue();
        ((JsonWebToken)validacao.SecurityToken).Claims.Where(c => c.Type == "amr").Select(c => c.Value).Should().Equal("pwd", "otp");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"RegistroAutenticacao\" where \"AcessoId\" = '{acesso.Id}' and \"Evento\" = 'CodigoEnviado'"))
            .Should().Be(1);
    }

    [Fact]
    public async Task CodigoErrado5Vezes_CodigoInvalidoESessaoParcialAcaba()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, Cargo.Gerente, unidades: [empresa.Loja1]);
        var navegador = new ClienteOidc(factory);
        await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha);
        var certo = await CodigoDoEmailAsync(acesso.Usuario);
        var errado = certo == "000000" ? "111111" : "000000";

        for (var i = 0; i < 5; i++)
        {
            var resposta = await navegador.PostAsync("/api/v1/autenticacao/codigo", new { codigo = errado });
            resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            using var json = await JsonAsync(resposta);
            json.RootElement.GetProperty("code").GetString().Should().Be("CODIGO_INVALIDO");
        }

        var depois = await navegador.PostAsync("/api/v1/autenticacao/codigo", new { codigo = certo });
        depois.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var sessao = JsonDocument.Parse(await navegador.Http.GetStringAsync("/api/v1/autenticacao/sessao", Ct));
        sessao.RootElement.GetProperty("etapa").ValueKind.Should().Be(JsonValueKind.Null, "a sessão parcial acabou");
    }

    [Fact]
    public async Task ReenviarAntesDe60s_429ComRetryAfter()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, Cargo.Administrador);
        var navegador = new ClienteOidc(factory);
        await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha);

        var resposta = await navegador.PostAsync("/api/v1/autenticacao/codigo/reenviar");

        resposta.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        resposta.Headers.RetryAfter!.Delta!.Value.TotalSeconds.Should().BeInRange(1, 60);
        using var json = await JsonAsync(resposta);
        json.RootElement.GetProperty("code").GetString().Should().Be("MUITAS_TENTATIVAS");
    }

    [Fact]
    public async Task ColaboradorComDoisFatores_TambemPassaPeloCodigo()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, doisFatores: true);
        var navegador = new ClienteOidc(factory);

        using var etapa = await JsonAsync(await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha));

        etapa.RootElement.GetProperty("etapa").GetString().Should().Be("CodigoEmail");
        (await CodigoDoEmailAsync(acesso.Usuario)).Should().MatchRegex("^[0-9]{6}$");
    }

    [Fact]
    public async Task CodigoSemSessao_401NaoAutorizado()
    {
        var resposta = await new ClienteOidc(factory).PostAsync("/api/v1/autenticacao/codigo", new { codigo = "123456" });

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var json = await JsonAsync(resposta);
        json.RootElement.GetProperty("code").GetString().Should().Be("NAO_AUTORIZADO");
    }
}

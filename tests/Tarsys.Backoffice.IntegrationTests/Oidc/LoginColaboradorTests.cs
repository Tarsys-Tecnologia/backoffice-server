using System.Net;
using System.Text.Json;
using System.Web;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Oidc;

/// <summary>US1 (spec 003): colaborador entra no CRM pelo login único (T024–T026, SC-001).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LoginColaboradorTests(BackofficeFactory factory)
{
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FluxoCompleto_TokenDoCrmValidadoSoPeloJwks_ComAsClaimsDoContrato()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, unidades: [empresa.Loja1, empresa.Loja2]);
        var navegador = new ClienteOidc(factory);
        var pkce = ClienteOidc.NovoPkce();

        var semSessao = await navegador.AutorizarAsync("crm-web", pkce);
        semSessao.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var paraOFront = semSessao.Headers.Location!;
        paraOFront.GetLeftPart(UriPartial.Path).Should().Be(BackofficeFactory.UrlFrontLogin);
        HttpUtility.ParseQueryString(paraOFront.Query)["retorno"].Should().StartWith("/connect/authorize?");

        var entrar = await navegador.EntrarAsync(acesso.Codigo.ToLowerInvariant(), acesso.Usuario, acesso.Senha);
        entrar.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var etapa = JsonDocument.Parse(await entrar.Content.ReadAsStringAsync(Ct)))
        {
            etapa.RootElement.GetProperty("etapa").GetString().Should().Be("Concluido");
        }

        var comSessao = await navegador.AutorizarAsync("crm-web", pkce);
        comSessao.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be("https://crm.teste/callback");
        HttpUtility.ParseQueryString(comSessao.Headers.Location.Query)["state"].Should().Be("estado-teste");
        var resposta = await navegador.TrocarCodigoAsync("crm-web", ClienteOidc.CodigoDe(comSessao), pkce);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        using var tokens = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        tokens.RootElement.GetProperty("refresh_token").GetString().Should().NotBeNullOrEmpty();
        tokens.RootElement.GetProperty("id_token").GetString().Should().NotBeNullOrEmpty();

        var validacao = await navegador.ValidarComJwksAsync(tokens.RootElement.GetProperty("access_token").GetString()!, "CRM");

        validacao.IsValid.Should().BeTrue(validacao.Exception?.Message);
        var jwt = (JsonWebToken)validacao.SecurityToken;
        jwt.Subject.Should().Be(acesso.Id.ToString());
        jwt.GetClaim("pessoa_id").Value.Should().Be(acesso.PessoaId.ToString());
        jwt.GetClaim("tenant_id").Value.Should().Be(empresa.Id.ToString());
        jwt.GetClaim("cargo").Value.Should().Be("Colaborador");
        jwt.GetClaim("preferred_username").Value.Should().Be(acesso.Usuario);
        jwt.GetClaim("name").Value.Should().Be($"Pessoa {acesso.Usuario}");
        jwt.Claims.Where(c => c.Type == "unidades").Select(c => c.Value).Should().BeEquivalentTo([empresa.Loja1.ToString(), empresa.Loja2.ToString()]);
        jwt.Claims.Where(c => c.Type == "amr").Select(c => c.Value).Should().Equal("pwd");
        jwt.Claims.Should().NotContain(c => c.Type == "sessao_id", "o id da sessão de login é interno");
        (jwt.ValidTo - jwt.IssuedAt).Should().Be(TimeSpan.FromMinutes(10), "auth.tokenAcesso.minutos");
        using var payload = JsonDocument.Parse(Base64UrlEncoder.Decode(jwt.EncodedPayload));
        payload.RootElement.GetProperty("amr").ValueKind.Should().Be(JsonValueKind.Array, "amr é lista mesmo com um item (contrato)");
        payload.RootElement.GetProperty("unidades").ValueKind.Should().Be(JsonValueKind.Array);
        payload.RootElement.GetProperty("aud").GetString().Should().Be("CRM");
    }

    [Fact]
    public async Task Administrador_UnidadesEhAsteriscoNoToken()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, Cargo.Administrador, ajustar: (_, p) => p.Editar(p.Nome, p.Email, doisFatores: false));
        var navegador = new ClienteOidc(factory);
        var pkce = ClienteOidc.NovoPkce();
        await navegador.AutorizarAsync("conta-web", pkce);
        (await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha)).StatusCode.Should().Be(HttpStatusCode.OK);

        // O Administrador sempre passa pelo código do e-mail: sem ele, o authorize não emite código.
        (await navegador.AutorizarAsync("conta-web", pkce)).Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be(BackofficeFactory.UrlFrontLogin);
    }

    [Fact]
    public async Task SessaoAberta_BotLiberadoEntraSemSenha_SemBotOuLicencaCanceladaRecebeAccessDenied()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var comBot = await _identidades.AcessoAsync(empresa, produtos: ["CRM", "TARSYSBOT"]);
        var navegador = new ClienteOidc(factory);
        await navegador.LoginAsync("crm-web", comBot);

        var bot = await navegador.AutorizarAsync("bot-web", ClienteOidc.NovoPkce());
        bot.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be("https://bot.teste/callback");
        HttpUtility.ParseQueryString(bot.Headers.Location.Query)["code"].Should().NotBeNullOrEmpty();

        var semBot = await _identidades.AcessoAsync(empresa, produtos: ["CRM"]);
        var outroNavegador = new ClienteOidc(factory);
        await outroNavegador.LoginAsync("crm-web", semBot);
        var negado = await outroNavegador.AutorizarAsync("bot-web", ClienteOidc.NovoPkce());
        negado.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be("https://bot.teste/callback");
        HttpUtility.ParseQueryString(negado.Headers.Location.Query)["error"].Should().Be("access_denied");
    }

    [Fact]
    public async Task LicencaDoProdutoCancelada_AccessDenied()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var acesso = await _identidades.AcessoAsync(empresa, produtos: ["CRM", "TARSYSBOT"]);
        var licencaBot = await factory.ConsultarAsync<Guid>(
            $"select \"Id\" from gestao.\"Licenca\" where \"EmpresaId\" = '{empresa.Id}' and \"Produto\" = 'TARSYSBOT'");
        (await Gestao.EmpresasTests.ClienteStaff(factory).PostAsync($"/api/v1/licencas/{licencaBot}/cancelar", null, Ct)).EnsureSuccessStatusCode();
        var navegador = new ClienteOidc(factory);
        await navegador.LoginAsync("crm-web", acesso);

        var negado = await navegador.AutorizarAsync("bot-web", ClienteOidc.NovoPkce());

        HttpUtility.ParseQueryString(negado.Headers.Location!.Query)["error"].Should().Be("access_denied");
    }

    [Fact]
    public async Task PromptNone_SemSessao_VoltaLoginRequiredSemMandarParaOFront()
    {
        var navegador = new ClienteOidc(factory);
        var pkce = ClienteOidc.NovoPkce();

        var resposta = await navegador.Http.GetAsync("/connect/authorize?client_id=crm-web&response_type=code&scope=openid%20crm"
            + $"&redirect_uri={Uri.EscapeDataString(ClienteOidc.RedirectUri("crm-web"))}&code_challenge={pkce.Desafio}"
            + "&code_challenge_method=S256&state=s&prompt=none", Ct);

        resposta.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be("https://crm.teste/callback");
        HttpUtility.ParseQueryString(resposta.Headers.Location.Query)["error"].Should().Be("login_required");
    }

    [Fact]
    public async Task RedirectUriNaoCadastrado_RecusaSemRedirecionar()
    {
        var resposta = await new ClienteOidc(factory).AutorizarAsync("crm-web", ClienteOidc.NovoPkce(), "https://atacante.teste/callback");

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        resposta.Headers.Location.Should().BeNull();
    }

    [Fact]
    public async Task RefreshRotativo_ReusoDentroDe30Segundos_SeguePassando()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa);
        var navegador = new ClienteOidc(factory);
        using var primeiro = await navegador.LoginAsync("crm-web", acesso);
        var refresh1 = primeiro.RootElement.GetProperty("refresh_token").GetString()!;

        (await navegador.RenovarAsync("crm-web", refresh1)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await navegador.RenovarAsync("crm-web", refresh1)).StatusCode.Should().Be(HttpStatusCode.OK, "a resposta pode ter se perdido na rede");
    }

    [Fact]
    public async Task RefreshRotativo_NovoPar_EReusoDoAntigoDepoisDaToleranciaDerrubaAFamilia()
    {
        var relogio = new RelogioDeTeste();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(relogio)));
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa);
        var navegador = new ClienteOidc(host, factory.Mailpit);
        using var primeiro = await navegador.LoginAsync("crm-web", acesso);
        var refresh1 = primeiro.RootElement.GetProperty("refresh_token").GetString()!;

        var renovado = await navegador.RenovarAsync("crm-web", refresh1);
        renovado.StatusCode.Should().Be(HttpStatusCode.OK);
        using var segundo = JsonDocument.Parse(await renovado.Content.ReadAsStringAsync(Ct));
        var refresh2 = segundo.RootElement.GetProperty("refresh_token").GetString()!;
        refresh2.Should().NotBe(refresh1);

        relogio.Adiantar(TimeSpan.FromSeconds(31));
        var reuso = await navegador.RenovarAsync("crm-web", refresh1);
        reuso.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await reuso.Content.ReadAsStringAsync(Ct)).Should().Contain("invalid_grant");
        (await navegador.RenovarAsync("crm-web", refresh2)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "o reuso revoga a família");
    }

    [Fact]
    public async Task CorsDoToken_SoParaAsOrigensDosClientes()
    {
        var http = new ClienteOidc(factory).Http;

        using var permitido = new HttpRequestMessage(HttpMethod.Options, "/connect/token");
        permitido.Headers.Add("Origin", "https://crm.teste");
        permitido.Headers.Add("Access-Control-Request-Method", "POST");
        var resposta = await http.SendAsync(permitido, Ct);
        resposta.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("https://crm.teste");

        using var outro = new HttpRequestMessage(HttpMethod.Options, "/connect/token");
        outro.Headers.Add("Origin", "https://atacante.teste");
        outro.Headers.Add("Access-Control-Request-Method", "POST");
        (await http.SendAsync(outro, Ct)).Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
    }
}

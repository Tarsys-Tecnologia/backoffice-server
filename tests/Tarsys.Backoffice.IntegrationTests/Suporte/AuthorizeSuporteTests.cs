using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Web;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>T012 (spec 006, US1; FR-008–FR-013; research R4, R5): o staff entra no produto do cliente em modo suporte.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class AuthorizeSuporteTests(BackofficeFactory factory)
{
    private readonly CenarioSuporte _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string _assunto = "Seu código de acesso Tarsys";

    /// <summary>O código do segundo login do mesmo staff (o primeiro e-mail é do login no painel).</summary>
    private async Task<JsonElement?> NovaMensagemAsync(string email, string anterior)
    {
        for (var i = 0; i < 40; i++)
        {
            var ultima = await factory.Mailpit.AguardarMensagemParaAsync(email, _assunto, TimeSpan.FromSeconds(10), Ct);
            if (ultima?.GetProperty("ID").GetString() != anterior)
            {
                return ultima;
            }

            await Task.Delay(250, Ct);
        }

        return null;
    }

    private static void ConferirClaimsDeSuporte(JsonElement claims, CenarioSuporte.StaffLogado staff, Guid empresaId, Guid sessaoId, string audiencia)
    {
        claims.GetProperty("aud").GetString().Should().Be(audiencia);
        claims.GetProperty("sub").GetString().Should().Be(staff.Acesso.Id.ToString(), "o sub é o acesso do staff (visão §7.6)");
        claims.GetProperty("pessoa_id").GetString().Should().Be(staff.Acesso.PessoaId.ToString());
        claims.GetProperty("name").GetString().Should().Be($"Pessoa {staff.Acesso.Usuario}");
        claims.GetProperty("preferred_username").GetString().Should().Be(staff.Acesso.Usuario);
        claims.GetProperty("tenant_id").GetString().Should().Be(empresaId.ToString(), "o token é da empresa cliente");
        claims.GetProperty("cargo").GetString().Should().Be("Administrador");
        claims.GetProperty("unidades").GetString().Should().Be("*");
        claims.GetProperty("amr").EnumerateArray().Select(a => a.GetString()).Should().Contain("otp", "o staff entrou com o código do e-mail");
        var act = claims.GetProperty("act");
        act.ValueKind.Should().Be(JsonValueKind.Object, "act é um objeto (RFC 8693)");
        act.GetProperty("sub").GetString().Should().Be(staff.Acesso.Id.ToString());
        act.GetProperty("name").GetString().Should().Be($"Pessoa {staff.Acesso.Usuario}");
        act.GetProperty("suporte_id").GetString().Should().Be(sessaoId.ToString());
        claims.TryGetProperty("sessao_id", out _).Should().BeFalse("claims internas não vão para o access token");
        claims.TryGetProperty("suporte_sessao_id", out _).Should().BeFalse("claims internas não vão para o access token");
    }

    [Fact]
    public async Task Bot_TokenDeSuporteComTenantDoClienteEAct_ValidoSoComJwks()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);

        using var tokens = await CenarioSuporte.EntrarNoProdutoAsync(staff.Navegador, "bot-web", sessaoId);

        var accessToken = tokens.RootElement.GetProperty("access_token").GetString()!;
        (await staff.Navegador.ValidarComJwksAsync(accessToken, "TARSYSBOT")).IsValid.Should().BeTrue();
        ConferirClaimsDeSuporte(CenarioSuporte.Claims(accessToken), staff, piloto.Id, sessaoId, "TARSYSBOT");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"RegistroAutenticacao\" where \"SessaoSuporteId\" = '{sessaoId}' and \"Evento\" = 'SuporteEntrada' " +
                $"and \"AcessoId\" = '{staff.Acesso.Id}' and \"EmpresaId\" = '{piloto.Id}'"))
            .Should().Be(1, "a entrada no produto entra no registro (FR-020)");

        var renovado = await staff.Navegador.RenovarAsync("bot-web", tokens.RootElement.GetProperty("refresh_token").GetString()!);
        renovado.StatusCode.Should().Be(HttpStatusCode.OK);
        using var novo = JsonDocument.Parse(await renovado.Content.ReadAsStringAsync(Ct));
        ConferirClaimsDeSuporte(CenarioSuporte.Claims(novo.RootElement.GetProperty("access_token").GetString()!), staff, piloto.Id, sessaoId, "TARSYSBOT");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"RegistroAutenticacao\" where \"SessaoSuporteId\" = '{sessaoId}' and \"Evento\" = 'SuporteEntrada'"))
            .Should().Be(1, "renovação não gera registro (research R7)");
    }

    [Fact]
    public async Task Crm_TambemEntra()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id, "CRM");

        using var tokens = await CenarioSuporte.EntrarNoProdutoAsync(staff.Navegador, "crm-web", sessaoId);

        ConferirClaimsDeSuporte(CenarioSuporte.Claims(tokens.RootElement.GetProperty("access_token").GetString()!), staff, piloto.Id, sessaoId, "CRM");
    }

    [Fact]
    public async Task LicencaSuspensa_Entra()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var licenca = await factory.ConsultarAsync<Guid>(
            $"select \"Id\" from gestao.\"Licenca\" where \"EmpresaId\" = '{piloto.Id}' and \"Produto\" = 'TARSYSBOT'");
        (await staff.Api.PostAsJsonAsync($"/api/v1/licencas/{licenca}/suspender", new { }, Ct)).IsSuccessStatusCode.Should().BeTrue();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);

        using var tokens = await CenarioSuporte.EntrarNoProdutoAsync(staff.Navegador, "bot-web", sessaoId);

        CenarioSuporte.Claims(tokens.RootElement.GetProperty("access_token").GetString()!).GetProperty("tenant_id").GetString()
            .Should().Be(piloto.Id.ToString(), "suspensa entra; o produto aplica somente leitura (Q6)");
    }

    [Fact]
    public async Task StaffSemLoginNoNavegador_VaiAoFrontDeLoginComOIdEDepoisEntra()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        var outroNavegador = new ClienteOidc(factory);
        var pkce = ClienteOidc.NovoPkce();

        var semSessao = await CenarioSuporte.AutorizarAsync(outroNavegador, "bot-web", sessaoId.ToString(), pkce);

        semSessao.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var retorno = HttpUtility.ParseQueryString(semSessao.Headers.Location!.Query)["retorno"]!;
        retorno.Should().Contain($"{CenarioSuporte.Parametro}={sessaoId}", "o retorno preserva o id da sessão de suporte");

        var email = $"{staff.Acesso.Usuario}@exemplo.test";
        var anterior = (await factory.Mailpit.AguardarMensagemParaAsync(email, _assunto, TimeSpan.FromSeconds(10), Ct))!.Value.GetProperty("ID").GetString();
        (await outroNavegador.EntrarAsync(staff.Acesso.Codigo, staff.Acesso.Usuario, staff.Acesso.Senha)).EnsureSuccessStatusCode();
        var mensagem = await NovaMensagemAsync(email, anterior!);
        var codigo = System.Text.RegularExpressions.Regex.Match(mensagem!.Value.GetProperty("Text").GetString()!, @"\b(\d{6})\b").Groups[1].Value;
        (await outroNavegador.PostAsync("/api/v1/autenticacao/codigo", new { codigo })).EnsureSuccessStatusCode();

        var depois = await outroNavegador.Http.GetAsync(retorno, Ct);
        CenarioSuporte.ErroOAuth(depois).Should().BeNull();
        ClienteOidc.CodigoDe(depois).Should().NotBeNullOrEmpty();
    }
}

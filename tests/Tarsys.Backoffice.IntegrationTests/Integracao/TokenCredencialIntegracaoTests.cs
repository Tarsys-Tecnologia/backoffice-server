using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenIddict.Abstractions;
using Tarsys.Backoffice.Api.Seguranca.Oidc;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Integracao;

/// <summary>Spec 009 ("Emissão do token", "Escopos", "Códigos de recusa"): o token das credenciais de integração.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class TokenCredencialIntegracaoTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Rota(Guid empresa) => $"/api/v1/empresas/{empresa}/credenciais-integracao";

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct)).RootElement.Clone();

    private async Task<Guid> CriarEmpresaAsync()
    {
        var resposta = await EmpresasTests.ClienteStaff(factory).PostAsJsonAsync("/api/v1/empresas", new
        {
            codigo = EmpresasTests.CodigoNovo(),
            nome = "Piloto do token de integração",
            documento = "12ABC34501DE35",
            contato = new { nome = "Maria", email = "maria@exemplo.test", telefone = "+5563999990000" },
            fusoHorario = "America/Araguaina",
            unidades = new[] { new { nome = "Loja" } },
        }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await JsonAsync(resposta)).GetProperty("id").GetGuid();
    }

    private static async Task<(Guid Id, string ClientId, string Segredo)> CriarCredencialAsync(HttpClient staff, Guid empresa)
    {
        var resposta = await staff.PostAsJsonAsync(Rota(empresa), new { produto = "CRM", descricao = "CRM do piloto chamando o Bot" }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        var corpo = await JsonAsync(resposta);
        return (corpo.GetProperty("id").GetGuid(), corpo.GetProperty("clientId").GetString()!, corpo.GetProperty("segredo").GetString()!);
    }

    private async Task<HttpResponseMessage> PedirAsync(string clientId, string segredo, string? escopo = null)
    {
        var campos = new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
            ["client_secret"] = segredo,
        };
        if (escopo is not null)
        {
            campos["scope"] = escopo;
        }

        return await new ClienteOidc(factory).Http.PostAsync("/connect/token", new FormUrlEncodedContent(campos), Ct);
    }

    private static async Task AssertRecusaAsync(HttpResponseMessage resposta, string erro)
    {
        var texto = await resposta.Content.ReadAsStringAsync(Ct);
        ((int)resposta.StatusCode).Should().BeOneOf([400, 401], texto);
        JsonDocument.Parse(texto).RootElement.GetProperty("error").GetString().Should().Be(erro);
    }

    [Fact]
    public async Task Troca_TokenComTenantAudienciaDoProdutoEscopoDeIntegracao()
    {
        var staff = EmpresasTests.ClienteStaff(factory);
        var empresa = await CriarEmpresaAsync();
        var (_, clientId, segredo) = await CriarCredencialAsync(staff, empresa);

        var resposta = await PedirAsync(clientId, segredo);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        var json = await JsonAsync(resposta);
        json.TryGetProperty("refresh_token", out _).Should().BeFalse();
        var validacao = await new ClienteOidc(factory).ValidarComJwksAsync(json.GetProperty("access_token").GetString()!, "CRM");
        validacao.IsValid.Should().BeTrue(validacao.Exception?.Message);
        var claims = validacao.Claims;
        claims["sub"].Should().Be(clientId);
        claims["tenant_id"].Should().Be(empresa.ToString());
        claims["scope"].ToString().Should().Be("crm.integracao");
        claims.Should().NotContainKey("pessoa_id");
        var validade = DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(claims["exp"], CultureInfo.InvariantCulture))
                       - DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(claims["iat"], CultureInfo.InvariantCulture));
        validade.TotalMinutes.Should().Be(10, "auth.tokenAcesso.minutos do sistema");
    }

    [Fact]
    public async Task EscopoPedidoIgualAoDaCredencial_Funciona_EOutroEscopo_400()
    {
        var empresa = await CriarEmpresaAsync();
        var (_, clientId, segredo) = await CriarCredencialAsync(EmpresasTests.ClienteStaff(factory), empresa);

        (await PedirAsync(clientId, segredo, "crm.integracao")).StatusCode.Should().Be(HttpStatusCode.OK);

        var outro = await PedirAsync(clientId, segredo, "backoffice.configuracao");
        outro.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        // O OpenIddict recusa escopo sem permissão do cliente com invalid_scope ou invalid_request, conforme a versão.
        JsonDocument.Parse(await outro.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("error").GetString()
            .Should().BeOneOf("invalid_scope", "invalid_request");
    }

    [Fact]
    public async Task DepoisDeRevogar_InvalidClient()
    {
        var staff = EmpresasTests.ClienteStaff(factory);
        var empresa = await CriarEmpresaAsync();
        var (id, clientId, segredo) = await CriarCredencialAsync(staff, empresa);
        (await PedirAsync(clientId, segredo)).StatusCode.Should().Be(HttpStatusCode.OK, "aquece qualquer cache do cliente");

        (await staff.PostAsync($"{Rota(empresa)}/{id}/revogar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await AssertRecusaAsync(await PedirAsync(clientId, segredo), "invalid_client");
    }

    [Fact]
    public async Task DepoisDeTrocarOSegredo_OAntigoERecusadoEONovoFunciona()
    {
        var staff = EmpresasTests.ClienteStaff(factory);
        var empresa = await CriarEmpresaAsync();
        var (id, clientId, segredo) = await CriarCredencialAsync(staff, empresa);
        (await PedirAsync(clientId, segredo)).StatusCode.Should().Be(HttpStatusCode.OK);

        var troca = await staff.PostAsync($"{Rota(empresa)}/{id}/trocar-segredo", null, Ct);
        var novo = (await JsonAsync(troca)).GetProperty("segredo").GetString()!;

        await AssertRecusaAsync(await PedirAsync(clientId, segredo), "invalid_client");
        (await PedirAsync(clientId, novo)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task EmpresaDesativada_InvalidClient_EAoReativarVoltaAFuncionar()
    {
        var staff = EmpresasTests.ClienteStaff(factory);
        var empresa = await CriarEmpresaAsync();
        var (_, clientId, segredo) = await CriarCredencialAsync(staff, empresa);

        (await staff.PostAsync($"/api/v1/empresas/{empresa}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await AssertRecusaAsync(await PedirAsync(clientId, segredo), "invalid_client");

        (await staff.PostAsync($"/api/v1/empresas/{empresa}/reativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await PedirAsync(clientId, segredo)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ClienteDeConfiguracao_SegueSemTenant()
    {
        var resposta = await PedirAsync("crm-api", BackofficeFactory.SegredoCrmApiTeste, "backoffice.configuracao");

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        var validacao = await new ClienteOidc(factory).ValidarComJwksAsync(
            (await JsonAsync(resposta)).GetProperty("access_token").GetString()!, "BACKOFFICE");
        validacao.Claims.Should().NotContainKey("tenant_id");
    }

    [Fact]
    public async Task ClienteDeIntegracao_SobreviveAoCadastroDosClientesDaConfiguracaoNaSubida()
    {
        var empresa = await CriarEmpresaAsync();
        var (_, clientId, segredo) = await CriarCredencialAsync(EmpresasTests.ClienteStaff(factory), empresa);

        // O mesmo que a API faz a cada subida: cadastra e atualiza só os clientes da configuração.
        var cadastro = factory.Services.GetServices<IHostedService>().OfType<CadastroClientesOidc>().Single();
        await cadastro.StartAsync(Ct);

        await using (var escopo = factory.Services.CreateAsyncScope())
        {
            (await escopo.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>().FindByClientIdAsync(clientId, Ct))
                .Should().NotBeNull("o cadastro da subida não apaga nem recria os clientes int-*");
        }

        (await PedirAsync(clientId, segredo)).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}

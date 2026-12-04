using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;
using static Tarsys.Backoffice.IntegrationTests.Produtos.ConfiguracaoApoio;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// T016 (spec 004, US1, cenários 1–6): o serviço do produto lê a configuração da empresa com ETag e 304; só o serviço
/// do próprio produto (FR-001 a FR-004, SC-004, SC-007).
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ConfiguracaoTests(BackofficeFactory factory)
{
    private static readonly ValidadorSchema _schema = ValidadorSchema.DoContrato("configuracao.v1.schema.json");
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CrmApi_200ValidoPeloSchema_ComVersaoIgualAoETag()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");

        var resposta = await LerAsync(factory, await TokenServicoAsync(factory, "crm-api"), empresa.Id, "CRM");

        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        var texto = await resposta.Content.ReadAsStringAsync(Ct);
        _schema.Validar(texto).Should().BeEmpty();
        using var json = JsonDocument.Parse(texto);
        json.RootElement.GetProperty("versao").GetString().Should().Be(ETag(resposta));
        resposta.Headers.ETag!.IsWeak.Should().BeTrue();
        json.RootElement.GetProperty("tenantId").GetGuid().Should().Be(empresa.Id);
        json.RootElement.GetProperty("produto").GetString().Should().Be("CRM");
    }

    [Fact]
    public async Task IfNoneMatch_IgualOuNaListaOuAsterisco_304SemCorpoComOMesmoETag()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var token = await TokenServicoAsync(factory, "crm-api");
        var etag = ETag(await LerAsync(factory, token, empresa.Id, "CRM"));

        foreach (var tags in new[] { new[] { etag }, ["W/\"outra\"", etag], ["*"] })
        {
            var resposta = await LerAsync(factory, token, empresa.Id, "CRM", tags);

            resposta.StatusCode.Should().Be(HttpStatusCode.NotModified, string.Join(", ", tags));
            (await resposta.Content.ReadAsByteArrayAsync(Ct)).Should().BeEmpty();
            ETag(resposta).Should().Be(etag);
        }
    }

    [Fact]
    public async Task IfNoneMatch_Diferente_200()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");

        var resposta = await LerAsync(factory, await TokenServicoAsync(factory, "crm-api"), empresa.Id, "CRM", "W/\"antiga\"");

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task MudancaNaEmpresaNaUnidadeENaLicenca_CadaUmaDaNovoETag()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var token = await TokenServicoAsync(factory, "crm-api");
        var staff = EmpresasTests.ClienteStaff(factory);
        var etag = ETag(await LerAsync(factory, token, empresa.Id, "CRM"));

        async Task<string> ConferirNovoETagAsync(string mudanca)
        {
            var resposta = await LerAsync(factory, token, empresa.Id, "CRM", etag);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK, mudanca);
            ETag(resposta).Should().NotBe(etag, mudanca);
            return ETag(resposta);
        }

        await factory.ConsultarAsync<int>($"update gestao.\"Empresa\" set \"Nome\" = 'Nome Novo' where \"Id\" = '{empresa.Id}' returning 1");
        etag = await ConferirNovoETagAsync("nome da empresa");

        (await staff.PostAsJsonAsync($"/api/v1/empresas/{empresa.Id}/unidades", new { nome = "Loja 3" }, Ct)).EnsureSuccessStatusCode();
        etag = await ConferirNovoETagAsync("unidade nova");

        var licenca = await factory.ConsultarAsync<Guid>($"select \"Id\" from gestao.\"Licenca\" where \"EmpresaId\" = '{empresa.Id}'");
        (await staff.PostAsync($"/api/v1/licencas/{licenca}/suspender", null, Ct)).EnsureSuccessStatusCode();
        await ConferirNovoETagAsync("licença suspensa");
    }

    [Fact]
    public async Task BotApi_EmCrm403Proibido_EmTarsysbot200()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var token = await TokenServicoAsync(factory, "bot-api");

        var crm = await LerAsync(factory, token, empresa.Id, "CRM");
        var bot = await LerAsync(factory, token, empresa.Id, "TARSYSBOT");

        crm.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using (var json = await JsonAsync(crm))
        {
            json.RootElement.GetProperty("code").GetString().Should().Be("PROIBIDO");
        }

        bot.StatusCode.Should().Be(HttpStatusCode.OK);
        _schema.Validar(await bot.Content.ReadAsStringAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task EmpresaInexistenteOuSemLicencaDoProduto_404NaoEncontrado()
    {
        var soCrm = await _identidades.EmpresaAsync("CRM");
        var token = await TokenServicoAsync(factory, "bot-api");

        foreach (var tenant in new[] { Guid.CreateVersion7(), soCrm.Id })
        {
            var resposta = await LerAsync(factory, token, tenant, "TARSYSBOT");

            resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
            using var json = await JsonAsync(resposta);
            json.RootElement.GetProperty("code").GetString().Should().Be("NAO_ENCONTRADO");
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("XPTO")]
    [InlineData("BACKOFFICE")]
    public async Task ProdutoAusenteOuDesconhecido_400Validacao(string? produto)
    {
        var empresa = await _identidades.EmpresaAsync("CRM");

        var resposta = await LerAsync(factory, await TokenServicoAsync(factory, "crm-api"), empresa.Id, produto);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await JsonAsync(resposta);
        json.RootElement.GetProperty("code").GetString().Should().Be("VALIDACAO");
    }

    [Fact]
    public async Task TokenDePessoaEDeStaff_403Proibido_SemToken_401NaoAutorizado()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var colaborador = await _identidades.AcessoAsync(empresa);
        var staff = await _identidades.AcessoAsync(Identidades.Tarsys, Cargo.StaffTarsys, produtos: ["BACKOFFICE"]);
        using var tokenPessoa = await new ClienteOidc(factory).LoginAsync("crm-web", colaborador);
        using var tokenStaff = await new ClienteOidc(factory).LoginComCodigoAsync("backoffice-web", staff);

        foreach (var token in new[] { tokenPessoa, tokenStaff })
        {
            var resposta = await LerAsync(factory, token.RootElement.GetProperty("access_token").GetString(), empresa.Id, "CRM");

            resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            using var json = await JsonAsync(resposta);
            json.RootElement.GetProperty("code").GetString().Should().Be("PROIBIDO");
        }

        var semToken = await LerAsync(factory, null, empresa.Id, "CRM");
        semToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        semToken.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        using var corpo = await JsonAsync(semToken);
        corpo.RootElement.GetProperty("code").GetString().Should().Be("NAO_AUTORIZADO");
    }

    [Fact]
    public async Task ChaveDoStaff_NaoAbreAConfiguracao()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        using var pedido = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/tenants/{empresa.Id}/configuracao?produto=CRM");
        pedido.Headers.Add("X-Chave-Staff", BackofficeFactory.ChaveStaffTeste);

        var resposta = await factory.CreateClient().SendAsync(pedido, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenInvalido_401()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");

        var resposta = await LerAsync(factory, "nao.e.um.token", empresa.Id, "CRM");

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        resposta.Headers.WwwAuthenticate.Should().Contain(h => h.Scheme == "Bearer");
    }
}

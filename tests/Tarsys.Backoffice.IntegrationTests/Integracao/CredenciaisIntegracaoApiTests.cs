using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Integracao;
using Tarsys.Backoffice.Domain.Identidade.Integracao;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Integracao;

/// <summary>Spec 009 ("Credenciais", "Auditoria das ações", "Atomicidade"): API do staff para as credenciais de integração.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class CredenciaisIntegracaoApiTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Rota(Guid empresa) => $"/api/v1/empresas/{empresa}/credenciais-integracao";

    private async Task<Guid> CriarEmpresaAsync()
    {
        var resposta = await EmpresasTests.ClienteStaff(factory).PostAsJsonAsync("/api/v1/empresas", new
        {
            codigo = EmpresasTests.CodigoNovo(),
            nome = "Piloto da integração",
            documento = "12ABC34501DE35",
            contato = new { nome = "Maria", email = "maria@exemplo.test", telefone = "+5563999990000" },
            fusoHorario = "America/Araguaina",
            unidades = new[] { new { nome = "Loja" } },
        }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return corpo.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct)).RootElement.Clone();

    private static async Task<(Guid Id, string ClientId, string Segredo)> CriarAsync(HttpClient staff, Guid empresa)
    {
        var resposta = await staff.PostAsJsonAsync(Rota(empresa), new { produto = "CRM", descricao = "CRM do piloto chamando o Bot" }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        resposta.Headers.CacheControl!.NoStore.Should().BeTrue("o segredo aparece uma vez");
        var corpo = await JsonAsync(resposta);
        return (corpo.GetProperty("id").GetGuid(), corpo.GetProperty("clientId").GetString()!, corpo.GetProperty("segredo").GetString()!);
    }

    private static async Task<JsonElement> ListarAsync(HttpClient staff, Guid empresa)
    {
        var resposta = await staff.GetAsync(Rota(empresa), Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return await JsonAsync(resposta);
    }

    private async Task<bool> SegredoConfereAsync(string clientId, string segredo)
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        var aplicacoes = escopo.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var aplicacao = await aplicacoes.FindByClientIdAsync(clientId, Ct);
        return aplicacao is not null && await aplicacoes.ValidateClientSecretAsync(aplicacao, segredo, Ct);
    }

    [Fact]
    public async Task Criar_Listar_Trocar_Revogar_FluxoCompletoComAuditoriaSemSegredo()
    {
        var staff = EmpresasTests.ClienteStaff(factory);
        var empresa = await CriarEmpresaAsync();

        var (id, clientId, segredo) = await CriarAsync(staff, empresa);
        clientId.Should().MatchRegex("^int-crm-[0-9a-f]{12}$");
        segredo.Should().HaveLength(43);
        (await SegredoConfereAsync(clientId, segredo)).Should().BeTrue("o cliente foi cadastrado no OpenIddict com o segredo");

        var lista = await ListarAsync(staff, empresa);
        lista.GetArrayLength().Should().Be(1);
        var item = lista[0];
        item.GetProperty("id").GetGuid().Should().Be(id);
        item.GetProperty("clientId").GetString().Should().Be(clientId);
        item.GetProperty("produto").GetString().Should().Be("CRM");
        item.GetProperty("situacao").GetString().Should().Be("Ativa");
        item.TryGetProperty("segredo", out _).Should().BeFalse();
        lista.GetRawText().Should().NotContain(segredo);

        var troca = await staff.PostAsync($"{Rota(empresa)}/{id}/trocar-segredo", null, Ct);
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        var novo = (await JsonAsync(troca)).GetProperty("segredo").GetString()!;
        novo.Should().NotBe(segredo).And.HaveLength(43);
        (await SegredoConfereAsync(clientId, novo)).Should().BeTrue();
        (await SegredoConfereAsync(clientId, segredo)).Should().BeFalse("o segredo antigo para de funcionar na hora");

        (await staff.PostAsync($"{Rota(empresa)}/{id}/revogar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await staff.PostAsync($"{Rota(empresa)}/{id}/revogar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ListarAsync(staff, empresa))[0].GetProperty("situacao").GetString().Should().Be("Revogada");
        (await SegredoConfereAsync(clientId, novo)).Should().BeFalse("revogar apaga o cliente do OpenIddict");
        (await staff.PostAsync($"{Rota(empresa)}/{id}/trocar-segredo", null, Ct)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        var acoes = await factory.LinhasAsync(
            $"select \"Acao\" from comum.\"Auditoria\" where \"Entidade\" = 'CredencialIntegracao' and \"EntidadeId\" = '{id}' and \"EmpresaId\" = '{empresa}' order by \"OcorreuEm\"");
        acoes.Select(l => (string)l[0]!).Should().Equal("Criado", "SegredoTrocado", "Revogado");
        foreach (var s in new[] { segredo, novo })
        {
            (await factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" a where strpos(a::text, '{s}') > 0")).Should().Be(0);
            (await factory.ConsultarAsync<long>($"select count(*) from identidade.\"CredencialIntegracao\" c where strpos(c::text, '{s}') > 0")).Should().Be(0);
            (await factory.ConsultarAsync<long>($"select count(*) from identidade.\"OidcAplicacao\" o where strpos(o::text, '{s}') > 0")).Should().Be(0);
        }
    }

    [Fact]
    public async Task Rotas_ComEmpresaErrada_404()
    {
        var staff = EmpresasTests.ClienteStaff(factory);
        var empresa = await CriarEmpresaAsync();
        var outra = await CriarEmpresaAsync();
        var (id, _, _) = await CriarAsync(staff, empresa);

        (await staff.PostAsync($"{Rota(outra)}/{id}/revogar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await staff.PostAsync($"{Rota(outra)}/{id}/trocar-segredo", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ListarAsync(staff, outra)).GetArrayLength().Should().Be(0);
        (await staff.PostAsJsonAsync(Rota(Guid.NewGuid()), new { produto = "CRM", descricao = "sem empresa" }, Ct)).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("BACKOFFICE", "descrição boa", HttpStatusCode.UnprocessableEntity)]
    [InlineData("NAOEXISTE", "descrição boa", HttpStatusCode.UnprocessableEntity)]
    [InlineData("CRM", "ab", HttpStatusCode.BadRequest)]
    public async Task Criar_Invalido(string produto, string descricao, HttpStatusCode esperado)
    {
        var empresa = await CriarEmpresaAsync();

        var resposta = await EmpresasTests.ClienteStaff(factory).PostAsJsonAsync(Rota(empresa), new { produto, descricao }, Ct);

        resposta.StatusCode.Should().Be(esperado);
    }

    [Fact]
    public async Task SemAcessoDoStaff_401() =>
        (await factory.CreateClient().GetAsync(Rota(Guid.NewGuid()), Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    [Fact]
    public async Task Criar_FalhaDepoisDeCadastrarOCliente_DesfazTudo()
    {
        var empresa = await CriarEmpresaAsync();
        var falso = new RepositorioQueFalha();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddScoped<ICredenciaisIntegracaoRepositorio>(_ => falso)));
        var staff = host.CreateClient();
        staff.DefaultRequestHeaders.Add("X-Chave-Staff", BackofficeFactory.ChaveStaffTeste);

        var resposta = await staff.PostAsJsonAsync(Rota(empresa), new { produto = "CRM", descricao = "vai falhar ao gravar" }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        falso.ClientId.Should().NotBeNull("a falha vem depois do CriarAsync no OpenIddict");
        await using var escopo = host.Services.CreateAsyncScope();
        (await escopo.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>().FindByClientIdAsync(falso.ClientId!, Ct))
            .Should().BeNull("a transação do command desfaz o cliente do OpenIddict");
        (await factory.ConsultarAsync<long>($"select count(*) from identidade.\"OidcAplicacao\" where \"ClientId\" = '{falso.ClientId}'")).Should().Be(0);
        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'CredencialIntegracao' and \"EmpresaId\" = '{empresa}'"))
            .Should().Be(0);
    }

    /// <summary>Repositório que falha ao gravar: o handler já chamou o <c>CriarAsync</c> do OpenIddict quando chega aqui.</summary>
    private sealed class RepositorioQueFalha : ICredenciaisIntegracaoRepositorio
    {
        public string? ClientId { get; private set; }

        public void Adicionar(CredencialIntegracao c)
        {
            ClientId = c.ClientId;
            throw new InvalidOperationException("Falha forçada pelo teste depois do cadastro no OpenIddict.");
        }

        public Task<CredencialIntegracao?> ObterAsync(Guid empresaId, Guid id, CancellationToken ct) => Task.FromResult<CredencialIntegracao?>(null);

        public Task<IReadOnlyList<CredencialIntegracao>> ListarAsync(Guid empresaId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CredencialIntegracao>>([]);

        public Task<CredencialIntegracao?> ObterPorClientIdAsync(string clientId, CancellationToken ct) => Task.FromResult<CredencialIntegracao?>(null);
    }
}

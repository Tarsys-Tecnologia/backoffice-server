using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Identidade;

/// <summary>T047 (spec 003, US4, FR-002, FR-030, FR-031a): o staff mantém os acessos das empresas.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class StaffAcessosTests(BackofficeFactory factory)
{
    private static readonly string[] _crm = ["CRM"];
    private readonly Identidades _identidades = new(factory);
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));

    private async Task<Guid> CriarAsync(Guid empresaId, object corpo)
    {
        var resposta = await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/acessos", corpo, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        resposta.Headers.Location!.ToString().Should().StartWith($"/api/v1/empresas/{empresaId}/acessos/");
        using var json = await JsonAsync(resposta);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task DefinirAdministrador_PendenteTodasAsUnidadesProdutosLicenciadosEConvite()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var usuario = $"adm{Guid.NewGuid():N}"[..12];

        var id = await CriarAsync(empresa.Id, new
        {
            nome = "Dono da Loja",
            usuario,
            email = $"{usuario}@exemplo.test",
            cargo = "Administrador",
            unidades = Array.Empty<Guid>(),
            produtos = Array.Empty<string>(),
        });

        using var detalhe = await JsonAsync(await _staff.GetAsync($"/api/v1/empresas/{empresa.Id}/acessos/{id}", Ct));
        detalhe.RootElement.GetProperty("situacao").GetString().Should().Be("Pendente");
        detalhe.RootElement.GetProperty("cargo").GetString().Should().Be("Administrador");
        detalhe.RootElement.GetProperty("produtos").EnumerateArray().Select(p => p.GetString()).Should().Equal("CRM");
        detalhe.RootElement.GetProperty("unidades").GetArrayLength().Should().Be(0, "Administrador vale para todas");
        detalhe.RootElement.GetProperty("versao").GetString().Should().NotBeNullOrEmpty();
        (await factory.Mailpit.AguardarMensagemParaAsync($"{usuario}@exemplo.test", "Seu acesso Tarsys: defina sua senha", TimeSpan.FromSeconds(15), Ct))
            .Should().NotBeNull();
        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Identidade.Acesso' and \"EntidadeId\" = '{id}'"))
            .Should().Be(1);
        (await factory.ConsultarAsync<long>("select count(*) from comum.\"Auditoria\" where \"Depois\"::text like '%HashSenha%'")).Should().Be(0);
    }

    [Fact]
    public async Task ColaboradorSemEmail_SenhaProvisoria_EntraETroca_DesativarDerruba_ReativarVolta()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var usuario = $"col{Guid.NewGuid():N}"[..12];
        var id = await CriarAsync(empresa.Id, new { nome = "Colaborador", usuario, cargo = "Colaborador", unidades = new[] { empresa.Loja1 }, produtos = _crm });

        var gerada = await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{id}/senha-provisoria", null, Ct);
        gerada.StatusCode.Should().Be(HttpStatusCode.OK);
        gerada.Headers.CacheControl!.NoStore.Should().BeTrue("a senha aparece uma vez");
        string senha;
        using (var json = await JsonAsync(gerada))
        {
            senha = json.RootElement.GetProperty("senhaProvisoria").GetString()!;
        }

        var navegador = new ClienteOidc(factory);
        using (var etapa = await JsonAsync(await navegador.EntrarAsync(empresa.Codigo, usuario, senha)))
        {
            etapa.RootElement.GetProperty("etapa").GetString().Should().Be("TrocarSenha");
        }

        (await navegador.PostAsync("/api/v1/autenticacao/trocar-senha", new { novaSenha = "senha nova do colaborador" })).EnsureSuccessStatusCode();
        var acesso = new Identidades.AcessoTeste(id, Guid.Empty, empresa.Id, empresa.Codigo, usuario, "senha nova do colaborador");
        using var tokens = await new ClienteOidc(factory).LoginAsync("crm-web", acesso);

        (await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{id}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await navegador.RenovarAsync("crm-web", tokens.RootElement.GetProperty("refresh_token").GetString()!)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await new ClienteOidc(factory).EntrarAsync(empresa.Codigo, usuario, acesso.Senha)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{id}/reativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await new ClienteOidc(factory).EntrarAsync(empresa.Codigo, usuario, acesso.Senha)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Editar_VersaoVelha409_UsuarioDuplicado409_ListaEFiltra()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var usuario = $"ed{Guid.NewGuid():N}"[..12];
        var id = await CriarAsync(empresa.Id, new { nome = "Editavel", usuario, cargo = "Colaborador", unidades = new[] { empresa.Loja1 }, produtos = _crm });
        string versao;
        using (var detalhe = await JsonAsync(await _staff.GetAsync($"/api/v1/empresas/{empresa.Id}/acessos/{id}", Ct)))
        {
            versao = detalhe.RootElement.GetProperty("versao").GetString()!;
        }

        var corpo = new { nome = "Editado", cargo = "Colaborador", unidades = new[] { empresa.Loja2 }, produtos = _crm, versao };
        (await _staff.PutAsJsonAsync($"/api/v1/empresas/{empresa.Id}/acessos/{id}", corpo, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _staff.PutAsJsonAsync($"/api/v1/empresas/{empresa.Id}/acessos/{id}", corpo, Ct)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var duplicado = await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresa.Id}/acessos",
            new { nome = "Outro", usuario, cargo = "Colaborador", unidades = new[] { empresa.Loja1 }, produtos = _crm }, Ct);
        duplicado.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using (var json = await JsonAsync(duplicado))
        {
            json.RootElement.GetProperty("code").GetString().Should().Be("USUARIO_DUPLICADO");
        }

        using var lista = await JsonAsync(await _staff.GetAsync($"/api/v1/empresas/{empresa.Id}/acessos?busca=editado", Ct));
        lista.RootElement.EnumerateArray().Select(a => a.GetProperty("id").GetGuid()).Should().Equal(id);
        (await _staff.GetAsync($"/api/v1/empresas/{Guid.CreateVersion7()}/acessos/{id}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task MesmoEmailEmDuasPessoas_ConvitesIndependentes()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var email = $"familia{Guid.NewGuid():N}"[..14] + "@exemplo.test";
        var a = await CriarAsync(empresa.Id, new { nome = "Pai", usuario = $"p{Guid.NewGuid():N}"[..10], email, cargo = "Gerente", unidades = new[] { empresa.Loja1 }, produtos = _crm });
        var b = await CriarAsync(empresa.Id, new { nome = "Filho", usuario = $"f{Guid.NewGuid():N}"[..10], email, cargo = "Gerente", unidades = new[] { empresa.Loja2 }, produtos = _crm });

        a.Should().NotBe(b);
        (await factory.ConsultarAsync<long>($"select count(*) from identidade.\"TokenUsoUnico\" where \"AcessoId\" in ('{a}', '{b}')")).Should().Be(2);
    }

    [Fact]
    public async Task UltimoAdministradorAtivo_NaoDesativa_403CargoNaoPermitido()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var admin = await _identidades.AcessoAsync(empresa, Tarsys.Backoffice.Domain.Identidade.Acessos.Cargo.Administrador);

        var resposta = await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{admin.Id}/desativar", null, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var json = await JsonAsync(resposta);
        json.RootElement.GetProperty("code").GetString().Should().Be("CARGO_NAO_PERMITIDO");
    }
}

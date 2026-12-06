using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;

/// <summary>T014 (spec 005, US2; FR-005–FR-009, FR-012; research R4): o Gerente cuida dos colaboradores das unidades dele.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class GerenteAcessosTests(BackofficeFactory factory)
{
    private static readonly string[] _crm = ["CRM"];
    private static readonly string[] _bot = ["TARSYSBOT"];
    private readonly CenarioMinhaEmpresa _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Usuario(string prefixo) => prefixo + Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task CriaColaboradorNasUnidadesDele_ComESemEmail_EVeOEmailCompleto()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.GerenteA1);
        var comEmail = Usuario("ce");

        var semEmail = await http.PostAsJsonAsync("/api/v1/acessos",
            new { nome = "Sem E-mail", usuario = Usuario("se"), cargo = "Colaborador", unidades = new[] { b.A.Loja1 }, produtos = _crm }, Ct);
        semEmail.StatusCode.Should().Be(HttpStatusCode.Created);
        var criado = await http.PostAsJsonAsync("/api/v1/acessos",
            new { nome = "Com E-mail", usuario = comEmail, email = $"{comEmail}@exemplo.test", cargo = "Colaborador", unidades = new[] { b.A.Loja1 }, produtos = _crm }, Ct);
        criado.StatusCode.Should().Be(HttpStatusCode.Created);
        Guid id;
        using (var json = await CenarioMinhaEmpresa.JsonAsync(criado))
        {
            id = json.RootElement.GetProperty("id").GetGuid();
        }

        using var detalhe = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync($"/api/v1/acessos/{id}", Ct));
        detalhe.RootElement.GetProperty("email").GetString().Should().Be($"{comEmail}@exemplo.test", "o Gerente vê o e-mail completo (Q2)");
        (await factory.Mailpit.AguardarMensagemParaAsync($"{comEmail}@exemplo.test", "Seu acesso Tarsys: defina sua senha", TimeSpan.FromSeconds(15), Ct))
            .Should().NotBeNull();
        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"EntidadeId\" = '{id}' and \"UsuarioId\" = '{b.GerenteA1.Id}'"))
            .Should().Be(1, "a auditoria grava o Gerente como autor (FR-012)");
    }

    [Theory]
    [InlineData("Gerente", false)]
    [InlineData("Administrador", false)]
    [InlineData("Colaborador", true)]
    public async Task NaoCriaOutroCargo_NemDaUnidadeQueNaoEDele_403(string cargo, bool naOutraUnidade)
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.GerenteA1);
        var usuario = Usuario("x");

        var resposta = await http.PostAsJsonAsync("/api/v1/acessos", new
        {
            nome = "Recusado",
            usuario,
            email = $"{usuario}@exemplo.test",
            cargo,
            unidades = naOutraUnidade ? new[] { b.A.Loja2 } : [b.A.Loja1],
            produtos = _crm,
        }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CenarioMinhaEmpresa.CodigoAsync(resposta)).Should().Be("CARGO_NAO_PERMITIDO");
        (await factory.ConsultarAsync<long>($"select count(*) from identidade.\"Acesso\" where \"Usuario\" = '{usuario}'")).Should().Be(0);
    }

    [Fact]
    public async Task Altera_MexeSoNasUnidadesDele_NaoMudaCargo_LiberaProdutoLicenciado()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.GerenteA1);
        var rota = $"/api/v1/acessos/{b.ColabA1A2.Id}";

        // Mandando só a A1, a A2 (que não é dele) fica.
        (await http.PutAsJsonAsync(rota, new { cargo = "Colaborador", unidades = new[] { b.A.Loja1 }, produtos = Array.Empty<string>(), versao = await _cenario.VersaoAsync(b.ColabA1A2.Id) }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        using (var detalhe = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync(rota, Ct)))
        {
            detalhe.RootElement.GetProperty("unidades").EnumerateArray().Select(u => u.GetGuid()).Should().BeEquivalentTo([b.A.Loja1, b.A.Loja2]);
            detalhe.RootElement.GetProperty("produtos").GetArrayLength().Should().Be(0);
        }

        (await http.PutAsJsonAsync(rota, new { cargo = "Colaborador", unidades = new[] { b.A.Loja1 }, produtos = _crm, versao = await _cenario.VersaoAsync(b.ColabA1A2.Id) }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent, "o Gerente libera produto licenciado (Q3)");

        var semLicenca = await http.PutAsJsonAsync(rota, new { cargo = "Colaborador", unidades = new[] { b.A.Loja1 }, produtos = _bot, versao = await _cenario.VersaoAsync(b.ColabA1A2.Id) }, Ct);
        semLicenca.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        var cargo = await http.PutAsJsonAsync(rota, new { cargo = "Gerente", unidades = new[] { b.A.Loja1 }, produtos = _crm, versao = await _cenario.VersaoAsync(b.ColabA1A2.Id) }, Ct);
        cargo.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CenarioMinhaEmpresa.CodigoAsync(cargo)).Should().Be("CARGO_NAO_PERMITIDO");

        var outraUnidade = await http.PutAsJsonAsync(rota, new { cargo = "Colaborador", unidades = new[] { b.A.Loja1, b.A.Loja2 }, produtos = _crm, versao = await _cenario.VersaoAsync(b.ColabA1A2.Id) }, Ct);
        outraUnidade.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Tirando a A1, sobra a A2: o colaborador sai do alcance do Gerente.
        (await http.PutAsJsonAsync(rota, new { cargo = "Colaborador", unidades = Array.Empty<Guid>(), produtos = _crm, versao = await _cenario.VersaoAsync(b.ColabA1A2.Id) }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await http.GetAsync(rota, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TirarAUltimaUnidade_400Validacao()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.GerenteA1);

        var resposta = await http.PutAsJsonAsync($"/api/v1/acessos/{b.ColabA1.Id}",
            new { cargo = "Colaborador", unidades = Array.Empty<Guid>(), produtos = _crm, versao = await _cenario.VersaoAsync(b.ColabA1.Id) }, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Desativa_Reativa_SenhaProvisoria_EReenviaConvite()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.GerenteA1);

        (await http.PostAsync($"/api/v1/acessos/{b.ColabA1.Id}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await http.PostAsync($"/api/v1/acessos/{b.ColabA1.Id}/reativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var senha = await http.PostAsync($"/api/v1/acessos/{b.ColabA1.Id}/senha-provisoria", null, Ct);
        senha.StatusCode.Should().Be(HttpStatusCode.OK);
        senha.Headers.CacheControl!.NoStore.Should().BeTrue();

        var usuario = Usuario("rc");
        var criado = await http.PostAsJsonAsync("/api/v1/acessos",
            new { nome = "Convite", usuario, email = $"{usuario}@exemplo.test", cargo = "Colaborador", unidades = new[] { b.A.Loja1 }, produtos = _crm }, Ct);
        using var json = await CenarioMinhaEmpresa.JsonAsync(criado);
        (await http.PostAsync($"/api/v1/acessos/{json.RootElement.GetProperty("id").GetGuid()}/reenviar-convite", null, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Lista_SoColaboradoresComUnidadeDele()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.GerenteA1);

        using var lista = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync("/api/v1/acessos", Ct));

        lista.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())
            .Should().BeEquivalentTo([b.ColabA1.Id, b.ColabA1A2.Id]);
        lista.RootElement.GetProperty("total").GetInt32().Should().Be(2);
    }
}

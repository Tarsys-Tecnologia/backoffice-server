using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>T018 (spec 007, US3; FR-019, FR-021, FR-023, FR-024, Q4, Q5): <c>MaxUsuarios</c> nas três liberações de produto.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LimiteUsuariosTests(BackofficeFactory factory)
{
    private static readonly string[] _bot = ["TARSYSBOT"];
    private static readonly string[] _crm = ["CRM"];
    private static readonly string[] _crmEBot = ["CRM", "TARSYSBOT"];
    private static readonly string[] _soCoreCrm = ["CRM.CORE"];
    private static readonly string[] _soCoreBot = ["BOT.CORE"];
    private readonly CenarioPlanos _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Montagem(Identidades.EmpresaTeste Empresa, CenarioPlanos.PlanoTeste PlanoBot, Identidades.AcessoTeste Admin,
        Identidades.AcessoTeste Ativo, Identidades.AcessoTeste Desativado);

    /// <summary>CRM sem limite e Bot com <c>MaxUsuarios</c>; Administrador só com o CRM; dois acessos com o Bot (Pendente e Ativo) e um desativado.</summary>
    private async Task<Montagem> MontarAsync(int? maxUsuarios = 2)
    {
        var crm = await _cenario.PlanoAsync("CRM", _soCoreCrm);
        var bot = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot,
            maxUsuarios is { } max ? new Dictionary<string, int> { ["MaxUsuarios"] = max } : null);
        var empresa = await _cenario.EmpresaAsync(crm, bot);
        var admin = await _cenario.Identidades.AcessoAsync(empresa, Cargo.Administrador, produtos: _crm, unidades: []);
        await _cenario.Identidades.AcessoAsync(empresa, produtos: _bot, ativo: false, comSenha: false);
        var ativo = await _cenario.Identidades.AcessoAsync(empresa, produtos: _bot);
        var desativado = await _cenario.Identidades.AcessoAsync(empresa, produtos: _bot,
            ajustar: (a, _) => a.Desativar(DateTimeOffset.UtcNow));
        return new Montagem(empresa, bot, admin, ativo, desativado);
    }

    private static object NovoAcesso(Identidades.EmpresaTeste empresa, string[] produtos, string cargo = "Colaborador", string? email = null) =>
        new { nome = "Novo", usuario = $"n{Guid.NewGuid():N}"[..12], email, cargo, unidades = new[] { empresa.Loja1 }, produtos };

    private Task<long> ComOBotAsync(Guid empresaId) =>
        factory.ConsultarAsync<long>($"""
            select count(*) from identidade."AcessoProduto" p join identidade."Acesso" a on a."Id" = p."AcessoId"
            where a."EmpresaId" = '{empresaId}' and p."Produto" = 'TARSYSBOT' and a."Situacao" <> 'Desativado'
            """);

    private static async Task DeveSerLimiteAsync(HttpResponseMessage resposta, params string[] produtos)
    {
        resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await CenarioPlanos.JsonAsync(resposta);
        json.RootElement.GetProperty("code").GetString().Should().Be("LIMITE_LICENCA_ATINGIDO");
        json.RootElement.GetProperty("errors").GetProperty("produtos").EnumerateArray().Select(p => p.GetString()).Should().Equal(produtos);
    }

    [Fact]
    public async Task SemVaga_AdministradorGerenteEStaffRecebem422_ENadaEGravado()
    {
        var m = await MontarAsync();
        var gerente = await _cenario.Identidades.AcessoAsync(m.Empresa, Cargo.Gerente, produtos: _crm, unidades: [m.Empresa.Loja1]);
        var admin = await _cenario.MinhaEmpresa.ClienteAsync(m.Admin);
        var doGerente = await _cenario.MinhaEmpresa.ClienteAsync(gerente);

        await DeveSerLimiteAsync(await admin.PostAsJsonAsync("/api/v1/acessos", NovoAcesso(m.Empresa, _bot), Ct), "TARSYSBOT");
        await DeveSerLimiteAsync(await doGerente.PostAsJsonAsync("/api/v1/acessos", NovoAcesso(m.Empresa, _bot), Ct), "TARSYSBOT");
        await DeveSerLimiteAsync(await _cenario.Staff.PostAsJsonAsync($"/api/v1/empresas/{m.Empresa.Id}/acessos", NovoAcesso(m.Empresa, _bot), Ct),
            "TARSYSBOT");
        await DeveSerLimiteAsync(await admin.PostAsJsonAsync("/api/v1/acessos", NovoAcesso(m.Empresa, _crmEBot), Ct), "TARSYSBOT");

        (await ComOBotAsync(m.Empresa.Id)).Should().Be(2);
        (await factory.ConsultarAsync<long>($"select count(*) from identidade.\"Acesso\" where \"EmpresaId\" = '{m.Empresa.Id}'"))
            .Should().Be(5, "admin, gerente, pendente, ativo e desativado; nenhum novo");
        (await admin.PostAsJsonAsync("/api/v1/acessos", NovoAcesso(m.Empresa, _crm), Ct)).StatusCode
            .Should().Be(HttpStatusCode.Created, "o CRM não tem limite");
    }

    [Fact]
    public async Task AcrescentarOBotOuReativar_SemVaga422_EditarQuemJaTinhaPassa_DepoisDeDesativarPassa()
    {
        var m = await MontarAsync();
        var admin = await _cenario.MinhaEmpresa.ClienteAsync(m.Admin);
        var soCrm = await _cenario.Identidades.AcessoAsync(m.Empresa, produtos: _crm);
        var comBot = await _cenario.Identidades.AcessoAsync(m.Empresa, produtos: _bot);
        _ = comBot; // terceiro com o Bot, posto direto no banco: o limite não tira ninguém (Q4)
        object Edicao(string[] produtos, string versao) => new { cargo = "Colaborador", unidades = new[] { m.Empresa.Loja1 }, produtos, versao };

        await DeveSerLimiteAsync(await admin.PutAsJsonAsync($"/api/v1/acessos/{soCrm.Id}",
            Edicao(_crmEBot, await _cenario.MinhaEmpresa.VersaoAsync(soCrm.Id)), Ct), "TARSYSBOT");
        await DeveSerLimiteAsync(await admin.PostAsync($"/api/v1/acessos/{m.Desativado.Id}/reativar", null, Ct), "TARSYSBOT");
        (await admin.PutAsJsonAsync($"/api/v1/acessos/{comBot.Id}", Edicao(_bot, await _cenario.MinhaEmpresa.VersaoAsync(comBot.Id)), Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent, "quem já tinha o Bot não pede vaga nova");

        (await admin.PostAsync($"/api/v1/acessos/{comBot.Id}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ComOBotAsync(m.Empresa.Id)).Should().Be(2);
        await DeveSerLimiteAsync(await admin.PostAsync($"/api/v1/acessos/{m.Desativado.Id}/reativar", null, Ct), "TARSYSBOT");

        (await admin.PostAsync($"/api/v1/acessos/{m.Ativo.Id}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.PostAsync($"/api/v1/acessos/{m.Desativado.Id}/reativar", null, Ct)).StatusCode
            .Should().Be(HttpStatusCode.NoContent, "com uma vaga livre, reativar passa");
        (await ComOBotAsync(m.Empresa.Id)).Should().Be(2);
    }

    [Fact]
    public async Task BaixarOLimite_NinguemPerde_ProximaLiberacao422_SubirLibera()
    {
        var m = await MontarAsync(maxUsuarios: 5);
        var admin = await _cenario.MinhaEmpresa.ClienteAsync(m.Admin);
        (await admin.PostAsJsonAsync("/api/v1/acessos", NovoAcesso(m.Empresa, _bot), Ct)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await admin.PostAsJsonAsync("/api/v1/acessos", NovoAcesso(m.Empresa, _bot), Ct)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ComOBotAsync(m.Empresa.Id)).Should().Be(4);

        var baixar = await _cenario.Staff.PutAsJsonAsync($"/api/v1/planos/{m.PlanoBot.Id}", new
        {
            nome = "Bot",
            modulos = _soCoreBot,
            limites = new Dictionary<string, int> { ["MaxUsuarios"] = 2 },
            versao = await _cenario.VersaoPlanoAsync(m.PlanoBot.Id),
        }, Ct);

        baixar.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ComOBotAsync(m.Empresa.Id)).Should().Be(4, "baixar o limite não tira o produto de ninguém (Q4)");
        await DeveSerLimiteAsync(await admin.PostAsJsonAsync("/api/v1/acessos", NovoAcesso(m.Empresa, _bot), Ct), "TARSYSBOT");
    }

    [Fact]
    public async Task VagasTotal_NaMinhaEmpresa_ComESemLimite_SessaoDeSuporteNaoConta()
    {
        var com = await MontarAsync();
        var sem = await MontarAsync(maxUsuarios: null);

        async Task<Dictionary<string, (int Usadas, JsonElement Total)>> ProdutosAsync(Identidades.AcessoTeste admin)
        {
            var http = await _cenario.MinhaEmpresa.ClienteAsync(admin);
            using var json = JsonDocument.Parse(await http.GetStringAsync("/api/v1/empresa", Ct));
            return json.RootElement.GetProperty("produtos").EnumerateArray().ToDictionary(
                p => p.GetProperty("produto").GetString()!, p => (p.GetProperty("vagasUsadas").GetInt32(), p.GetProperty("vagasTotal").Clone()));
        }

        var comLimite = await ProdutosAsync(com.Admin);
        var semLimite = await ProdutosAsync(sem.Admin);

        comLimite["TARSYSBOT"].Usadas.Should().Be(2, "Pendente e Ativo contam; o desativado não; a sessão de suporte não é acesso da empresa");
        comLimite["TARSYSBOT"].Total.GetInt32().Should().Be(2);
        comLimite["CRM"].Total.ValueKind.Should().Be(JsonValueKind.Null);
        semLimite["TARSYSBOT"].Total.ValueKind.Should().Be(JsonValueKind.Null);
        (await (await _cenario.MinhaEmpresa.ClienteAsync(sem.Admin)).PostAsJsonAsync("/api/v1/acessos", NovoAcesso(sem.Empresa, _bot), Ct))
            .StatusCode.Should().Be(HttpStatusCode.Created, "sem MaxUsuarios não há teto");
    }
}

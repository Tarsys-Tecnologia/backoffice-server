using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;

/// <summary>
/// T016 (spec 005, US3; FR-002, FR-003, FR-020, SC-002): ator × rota × alvo. Fora do alcance, toda rota responde 404
/// <c>NAO_ENCONTRADO</c> e nada muda no banco; as listas só trazem o que o ator pode ver.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class IsolamentoMinhaEmpresaTests(BackofficeFactory factory)
{
    private static readonly string[] _crm = ["CRM"];
    private readonly CenarioMinhaEmpresa _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>As seis rotas que recebem o id de um acesso.</summary>
    public static TheoryData<string> Rotas => ["GET", "PUT", "desativar", "reativar", "senha-provisoria", "reenviar-convite"];

    private static async Task<HttpResponseMessage> ChamarAsync(HttpClient http, string rota, Guid alvo, Guid unidade) => rota switch
    {
        "GET" => await http.GetAsync($"/api/v1/acessos/{alvo}", Ct),
        "PUT" => await http.PutAsJsonAsync($"/api/v1/acessos/{alvo}",
            new { cargo = "Colaborador", unidades = new[] { unidade }, produtos = _crm, versao = "1" }, Ct),
        _ => await http.PostAsync($"/api/v1/acessos/{alvo}/{rota}", null, Ct),
    };

    /// <summary>Retrato do alvo (situação, cargo, versão, senha, unidades, convites) para provar que nada mudou.</summary>
    private Task<string> RetratoAsync(Guid acessoId) => factory.ConsultarAsync<string>(
        $"""
         select a."Situacao" || '|' || a."Cargo" || '|' || a.xmin::text || '|' || p.xmin::text || '|'
                || (select count(*) from identidade."AcessoUnidade" u where u."AcessoId" = a."Id") || '|'
                || (select count(*) from identidade."TokenUsoUnico" t where t."AcessoId" = a."Id")
         from identidade."Acesso" a join identidade."Pessoa" p on p."Id" = a."PessoaId" where a."Id" = '{acessoId}'
         """);

    private async Task Fora404Async(HttpClient http, string rota, Guid alvo, Guid unidade)
    {
        var antes = await RetratoAsync(alvo);

        var resposta = await ChamarAsync(http, rota, alvo, unidade);

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound, $"{rota} sobre {alvo}");
        (await CenarioMinhaEmpresa.CodigoAsync(resposta)).Should().Be("NAO_ENCONTRADO");
        (await RetratoAsync(alvo)).Should().Be(antes, "nada muda fora do alcance");
    }

    [Theory]
    [MemberData(nameof(Rotas))]
    public async Task AdministradorDeOutraEmpresa_404EmTodaRota(string rota)
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.AdminB);

        await Fora404Async(http, rota, b.ColabA1.Id, b.B.Loja1);
        await Fora404Async(http, rota, b.AdminA.Id, b.B.Loja1);
    }

    [Theory]
    [MemberData(nameof(Rotas))]
    public async Task Gerente_SobreColaboradorDeOutraUnidade_Gerente_EAdministrador_404(string rota)
    {
        var b = await _cenario.MontarAsync();
        var outroGerente = await _cenario.Identidades.AcessoAsync(b.A, Cargo.Gerente, unidades: [b.A.Loja1]);
        var http = await _cenario.ClienteAsync(b.GerenteA1);

        await Fora404Async(http, rota, b.ColabA2.Id, b.A.Loja1);
        await Fora404Async(http, rota, outroGerente.Id, b.A.Loja1);
        await Fora404Async(http, rota, b.AdminA.Id, b.A.Loja1);
        await Fora404Async(http, rota, b.ColabB.Id, b.A.Loja1);
    }

    [Fact]
    public async Task Listas_NaoTrazemNadaForaDoAlcance()
    {
        var b = await _cenario.MontarAsync();
        var gerente = await _cenario.ClienteAsync(b.GerenteA1);
        var adminB = await _cenario.ClienteAsync(b.AdminB);

        using var doGerente = await CenarioMinhaEmpresa.JsonAsync(await gerente.GetAsync($"/api/v1/acessos?tamanhoPagina=100&unidadeId={b.A.Loja2}", Ct));
        doGerente.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())
            .Should().Equal([b.ColabA1A2.Id], "o filtro por unidade não abre o alcance do Gerente");
        using var daB = await CenarioMinhaEmpresa.JsonAsync(await adminB.GetAsync("/api/v1/acessos?tamanhoPagina=100", Ct));
        daB.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())
            .Should().BeEquivalentTo([b.AdminB.Id, b.ColabB.Id]);
    }

    [Fact]
    public async Task GerenteQuePerdeuAUnidade_PerdeOAlcanceNoPedidoSeguinte()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.GerenteA1);
        (await http.GetAsync($"/api/v1/acessos/{b.ColabA1.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        var staff = Gestao.EmpresasTests.ClienteStaff(factory);
        (await staff.PutAsJsonAsync($"/api/v1/empresas/{b.A.Id}/acessos/{b.GerenteA1.Id}", new
        {
            nome = $"Pessoa {b.GerenteA1.Usuario}",
            email = $"{b.GerenteA1.Usuario}@exemplo.test",
            cargo = "Gerente",
            unidades = new[] { b.A.Loja2 },
            produtos = _crm,
            versao = await _cenario.VersaoAsync(b.GerenteA1.Id),
        }, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await http.GetAsync($"/api/v1/acessos/{b.ColabA1.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound, "o ator é relido do banco (FR-003)");
        (await http.GetAsync($"/api/v1/acessos/{b.ColabA2.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GerenteRebaixado_403NoPedidoSeguinte()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.GerenteA1);
        var admin = await _cenario.ClienteAsync(b.AdminA);

        (await admin.PutAsJsonAsync($"/api/v1/acessos/{b.GerenteA1.Id}",
            new { cargo = "Colaborador", unidades = new[] { b.A.Loja1 }, produtos = _crm, versao = await _cenario.VersaoAsync(b.GerenteA1.Id) }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var resposta = await http.GetAsync("/api/v1/acessos", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CenarioMinhaEmpresa.CodigoAsync(resposta)).Should().Be("PROIBIDO");
    }
}

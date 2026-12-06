using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;

/// <summary>T020 (spec 005, US5; FR-010, Q4): ninguém mexe no próprio acesso pela área "Minha empresa".</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProprioAcessoTests(BackofficeFactory factory)
{
    private static readonly string[] _crm = ["CRM"];
    private readonly CenarioMinhaEmpresa _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Acoes => ["PUT", "desativar", "reativar", "senha-provisoria", "reenviar-convite"];

    private Task<string> RetratoAsync(Guid acessoId) => factory.ConsultarAsync<string>(
        $"select a.xmin::text || '|' || p.xmin::text from identidade.\"Acesso\" a join identidade.\"Pessoa\" p on p.\"Id\" = a.\"PessoaId\" where a.\"Id\" = '{acessoId}'");

    private async Task ProibidoAsync(HttpClient http, string acao, Guid proprio, Guid unidade)
    {
        var antes = await RetratoAsync(proprio);
        var resposta = acao == "PUT"
            ? await http.PutAsJsonAsync($"/api/v1/acessos/{proprio}",
                new { cargo = "Administrador", unidades = new[] { unidade }, produtos = _crm, versao = await _cenario.VersaoAsync(proprio) }, Ct)
            : await http.PostAsync($"/api/v1/acessos/{proprio}/{acao}", null, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, acao);
        (await CenarioMinhaEmpresa.CodigoAsync(resposta)).Should().Be("CARGO_NAO_PERMITIDO");
        (await RetratoAsync(proprio)).Should().Be(antes, "nada muda");
    }

    [Theory]
    [MemberData(nameof(Acoes))]
    public async Task AdministradorEGerente_SobreOProprioAcesso_403(string acao)
    {
        var b = await _cenario.MontarAsync();

        await ProibidoAsync(await _cenario.ClienteAsync(b.AdminA), acao, b.AdminA.Id, b.A.Loja1);
        await ProibidoAsync(await _cenario.ClienteAsync(b.GerenteA1), acao, b.GerenteA1.Id, b.A.Loja1);
    }

    [Fact]
    public async Task Administrador_VeOProprioAcesso()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.AdminA);

        (await http.GetAsync($"/api/v1/acessos/{b.AdminA.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        using var lista = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync("/api/v1/acessos", Ct));
        lista.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Contain(b.AdminA.Id);
    }
}

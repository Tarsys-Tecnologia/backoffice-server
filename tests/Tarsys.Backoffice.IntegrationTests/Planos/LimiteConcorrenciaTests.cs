using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>T020 (spec 007, US3; FR-022, R8): a última vaga não é dada duas vezes, nem em pedidos simultâneos.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LimiteConcorrenciaTests(BackofficeFactory factory)
{
    private static readonly string[] _bot = ["TARSYSBOT"];
    private static readonly string[] _crm = ["CRM"];
    private static readonly string[] _soCoreCrm = ["CRM.CORE"];
    private static readonly string[] _soCoreBot = ["BOT.CORE"];
    private readonly CenarioPlanos _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UltimaVagaDoBot_DuasCriacoesEmParalelo_UmaPassaEOutraRecebe422()
    {
        var crm = await _cenario.PlanoAsync("CRM", _soCoreCrm);
        var bot = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot, new Dictionary<string, int> { ["MaxUsuarios"] = 2 });
        var empresa = await _cenario.EmpresaAsync(crm, bot);
        await _cenario.Identidades.AcessoAsync(empresa, produtos: _bot);
        var admin = await _cenario.Identidades.AcessoAsync(empresa, Cargo.Administrador, produtos: _crm, unidades: []);
        var http = await _cenario.MinhaEmpresa.ClienteAsync(admin);

        Task<HttpResponseMessage> Criar() => http.PostAsJsonAsync("/api/v1/acessos",
            new { nome = "Paralelo", usuario = $"p{Guid.NewGuid():N}"[..12], cargo = "Colaborador", unidades = new[] { empresa.Loja1 }, produtos = _bot },
            Ct);

        var respostas = await Task.WhenAll(Criar(), Criar(), Criar());

        respostas.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        respostas.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity).Should().Be(2);
        (await factory.ConsultarAsync<long>($"""
            select count(*) from identidade."AcessoProduto" p join identidade."Acesso" a on a."Id" = p."AcessoId"
            where a."EmpresaId" = '{empresa.Id}' and p."Produto" = 'TARSYSBOT' and a."Situacao" <> 'Desativado'
            """)).Should().Be(2);
    }

    [Fact]
    public async Task UltimaUnidade_DuasCriacoesEmParalelo_UmaPassaEOutraRecebe422()
    {
        var crm = await _cenario.PlanoAsync("CRM", _soCoreCrm, new Dictionary<string, int> { ["MaxUnidades"] = 3 });
        var empresa = await _cenario.EmpresaAsync(crm);

        Task<HttpResponseMessage> Incluir() =>
            _cenario.Staff.PostAsJsonAsync($"/api/v1/empresas/{empresa.Id}/unidades", new { nome = $"Loja {Guid.NewGuid():N}"[..16] }, Ct);

        var respostas = await Task.WhenAll(Incluir(), Incluir(), Incluir());

        respostas.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        respostas.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity).Should().Be(2);
        (await factory.ConsultarAsync<long>($"select count(*) from gestao.\"Unidade\" where \"EmpresaId\" = '{empresa.Id}' and \"Ativa\""))
            .Should().Be(3);
    }
}

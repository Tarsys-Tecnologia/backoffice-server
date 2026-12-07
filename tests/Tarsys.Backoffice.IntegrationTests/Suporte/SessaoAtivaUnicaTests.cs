using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>T023 (spec 006, US2; FR-004, Q3): uma sessão ativa por staff, empresa e produto.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class SessaoAtivaUnicaTests(BackofficeFactory factory)
{
    private readonly CenarioSuporte _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MesmaEmpresaEProduto_409ComOId_OutroProdutoOuEmpresa_201_DepoisDeEncerrarOuVencer_201()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var outra = await _cenario.PilotoAsync();
        var ativa = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);

        var repetida = await CenarioSuporte.AbrirAsync(staff.Api, piloto.Id);
        repetida.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using (var problema = await CenarioSuporte.JsonAsync(repetida))
        {
            problema.RootElement.GetProperty("code").GetString().Should().Be("CONFLITO");
            problema.RootElement.GetProperty("detail").GetString().Should().Contain(ativa.ToString(), "o painel oferece a ativa (Q3)");
        }

        (await CenarioSuporte.AbrirAsync(staff.Api, piloto.Id, "CRM")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await CenarioSuporte.AbrirAsync(staff.Api, outra.Id)).StatusCode.Should().Be(HttpStatusCode.Created);
        var colega = await _cenario.StaffAsync();
        (await CenarioSuporte.AbrirAsync(colega.Api, piloto.Id)).StatusCode.Should().Be(HttpStatusCode.Created, "a regra é por staff");

        (await staff.Api.PostAsJsonAsync($"/api/v1/suporte/sessoes/{ativa}/encerrar", new { }, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var depoisDeEncerrar = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);

        await factory.ConsultarAsync<object>(
            $"update identidade.\"SessaoSuporte\" set \"FimPrevisto\" = now() - interval '1 minute' where \"Id\" = '{depoisDeEncerrar}'");
        (await CenarioSuporte.AbrirAsync(staff.Api, piloto.Id)).StatusCode.Should().Be(HttpStatusCode.Created, "a vencida não conta");
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;
using Tarsys.Backoffice.IntegrationTests.Produtos;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>T027 (spec 006, US3; FR-006, FR-017, FR-018, FR-021; research R8): lista e detalhe das sessões de suporte.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ConsultaSessoesSuporteTests(BackofficeFactory factory)
{
    private readonly CenarioSuporte _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonDocument> ListarAsync(HttpClient api, string filtros)
    {
        var resposta = await api.GetAsync($"/api/v1/suporte/sessoes?{filtros}", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, filtros);
        return await CenarioSuporte.JsonAsync(resposta);
    }

    private static List<Guid> Ids(JsonDocument lista) =>
        lista.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();

    [Fact]
    public async Task Lista_FiltrosOrdemPaginacao_EDetalheIgualAoItem()
    {
        var staff = await _cenario.StaffAsync();
        var colega = await _cenario.StaffAsync();
        var revogado = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var ativa = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        var encerrada = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id, "CRM");
        (await colega.Api.PostAsJsonAsync($"/api/v1/suporte/sessoes/{encerrada}/encerrar", new { }, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var expirada = await CenarioSuporte.AbrirIdAsync(colega.Api, piloto.Id);
        await factory.ConsultarAsync<object>(
            $"update identidade.\"SessaoSuporte\" set \"FimPrevisto\" = now() - interval '1 minute' where \"Id\" = '{expirada}'");
        var daRevogacao = await CenarioSuporte.AbrirIdAsync(revogado.Api, piloto.Id);
        (await colega.Api.PostAsJsonAsync($"/api/v1/empresas/{Identidades.Tarsys.Id}/acessos/{revogado.Acesso.Id}/desativar", new { }, Ct))
            .IsSuccessStatusCode.Should().BeTrue();

        using (var todas = await ListarAsync(staff.Api, $"empresaId={piloto.Id}"))
        {
            todas.RootElement.GetProperty("total").GetInt32().Should().Be(4);
            todas.RootElement.GetProperty("pagina").GetInt32().Should().Be(1);
            todas.RootElement.GetProperty("tamanhoPagina").GetInt32().Should().Be(50);
            Ids(todas).Should().Equal([daRevogacao, expirada, encerrada, ativa], "do início mais recente para o mais antigo");
            var item = todas.RootElement.GetProperty("itens").EnumerateArray().First(i => i.GetProperty("id").GetGuid() == daRevogacao);
            item.GetProperty("empresa").GetProperty("codigo").GetString().Should().Be(piloto.Codigo);
            item.GetProperty("empresa").GetProperty("nome").GetString().Should().Be($"Empresa {piloto.Codigo}");
            item.GetProperty("motivoEncerramento").GetString().Should().Be("AcessoDoStaffRevogado");
            item.GetProperty("encerradaPor").ValueKind.Should().Be(JsonValueKind.Null, "na revogação ninguém encerrou à mão");

            var doItem = todas.RootElement.GetProperty("itens").EnumerateArray().First(i => i.GetProperty("id").GetGuid() == encerrada).GetRawText();
            using var detalhe = await CenarioSuporte.JsonAsync(await staff.Api.GetAsync($"/api/v1/suporte/sessoes/{encerrada}", Ct));
            detalhe.RootElement.GetRawText().Should().Be(doItem, "o detalhe é igual ao item (FR-018)");
            detalhe.RootElement.GetProperty("encerradaPor").GetProperty("id").GetGuid().Should().Be(colega.Acesso.Id);
        }

        foreach (var (filtro, esperado) in new (string, Guid[])[]
                 {
                     ("situacao=Ativa", [ativa]),
                     ("situacao=Encerrada", [daRevogacao, encerrada]),
                     ("situacao=Expirada", [expirada]),
                     ($"staffId={colega.Acesso.Id}", [expirada]),
                     ("produto=CRM", [encerrada]),
                 })
        {
            using var lista = await ListarAsync(staff.Api, $"empresaId={piloto.Id}&{filtro}");
            Ids(lista).Should().Equal(esperado, filtro);
        }

        using (var pagina2 = await ListarAsync(staff.Api, $"empresaId={piloto.Id}&pagina=2&tamanhoPagina=3"))
        {
            Ids(pagina2).Should().Equal([ativa]);
            pagina2.RootElement.GetProperty("total").GetInt32().Should().Be(4);
        }

        (await staff.Api.GetAsync("/api/v1/suporte/sessoes?tamanhoPagina=101", Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await staff.Api.GetAsync("/api/v1/suporte/sessoes?situacao=Outra", Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var inexistente = await staff.Api.GetAsync($"/api/v1/suporte/sessoes/{Guid.CreateVersion7()}", Ct);
        inexistente.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CenarioSuporte.CodigoAsync(inexistente)).Should().Be("NAO_ENCONTRADO");
    }

    [Fact]
    public async Task SoOStaff_ChaveConsulta_OutrosTokens403_SemCredencial401()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);

        (await _cenario.ComChave().GetAsync($"/api/v1/suporte/sessoes?empresaId={piloto.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _cenario.ComChave().GetAsync($"/api/v1/suporte/sessoes/{sessaoId}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        var admin = await _cenario.Identidades.AcessoAsync(piloto, Cargo.Administrador, unidades: []);
        var colaborador = await _cenario.Identidades.AcessoAsync(piloto, produtos: ["TARSYSBOT"]);
        using var bot = await new ClienteOidc(factory).LoginAsync("bot-web", colaborador);
        var outros = new[]
        {
            await new CenarioMinhaEmpresa(factory).ClienteAsync(admin),
            _cenario.ComToken(bot.RootElement.GetProperty("access_token").GetString()!),
            _cenario.ComToken(await ConfiguracaoApoio.TokenServicoAsync(factory, "crm-api")),
        };
        foreach (var http in outros)
        {
            (await http.GetAsync("/api/v1/suporte/sessoes", Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await http.GetAsync($"/api/v1/suporte/sessoes/{sessaoId}", Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        (await factory.CreateClient().GetAsync("/api/v1/suporte/sessoes", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

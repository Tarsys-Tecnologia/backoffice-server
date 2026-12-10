using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T015 (spec 008, US1, FR-001–FR-004): preço do plano, catálogo de extras e prévia da mensalidade.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class PrecosTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task DeveSerAsync(HttpResponseMessage resposta, HttpStatusCode status) =>
        resposta.StatusCode.Should().Be(status, await resposta.Content.ReadAsStringAsync(Ct));

    private Task<long> AuditoriasAsync(string entidade, string entidadeId) =>
        factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" where \"Entidade\" = '{entidade}' and \"EntidadeId\" = '{entidadeId}'");

    [Fact]
    public async Task PrecoDoPlano_GravaRemoveEAudita()
    {
        var plano = await _cenario.PlanoComPrecoAsync(null);
        var auditorias = await AuditoriasAsync("Gestao.Plano", plano.Id.ToString());

        await DeveSerAsync(await _cenario.PrecoPlanoAsync(plano.Id, 14990, await _cenario.Planos.VersaoPlanoAsync(plano.Id)), HttpStatusCode.NoContent);
        using (var lido = await _cenario.Planos.DetalhePlanoAsync(plano.Id))
        {
            lido.RootElement.GetProperty("precoMensal").GetInt64().Should().Be(14990);
        }

        var resumo = JsonDocument.Parse(await _cenario.Staff.GetStringAsync("/api/v1/planos?produto=TARSYSBOT", Ct)).RootElement.EnumerateArray()
            .Single(p => p.GetProperty("id").GetGuid() == plano.Id);
        resumo.GetProperty("precoMensal").GetInt64().Should().Be(14990, "a lista também mostra o preço");

        await DeveSerAsync(await _cenario.PrecoPlanoAsync(plano.Id, null, await _cenario.Planos.VersaoPlanoAsync(plano.Id)), HttpStatusCode.NoContent);
        using (var lido = await _cenario.Planos.DetalhePlanoAsync(plano.Id))
        {
            lido.RootElement.GetProperty("precoMensal").ValueKind.Should().Be(JsonValueKind.Null, "sem preço = não gera fatura");
        }

        (await AuditoriasAsync("Gestao.Plano", plano.Id.ToString())).Should().Be(auditorias + 2);
    }

    [Fact]
    public async Task PrecoDoPlano_Negativo400_VersaoVelha409_Inexistente404()
    {
        var plano = await _cenario.PlanoComPrecoAsync(null);
        var versao = await _cenario.Planos.VersaoPlanoAsync(plano.Id);

        var negativo = await _cenario.PrecoPlanoAsync(plano.Id, -1, versao);
        await DeveSerAsync(negativo, HttpStatusCode.BadRequest);
        using (var json = await CenarioCobranca.JsonAsync(negativo))
        {
            json.RootElement.GetProperty("errors").TryGetProperty("precoMensal", out _).Should().BeTrue();
        }

        await DeveSerAsync(await _cenario.PrecoPlanoAsync(plano.Id, 100, versao), HttpStatusCode.NoContent);
        var velha = await _cenario.PrecoPlanoAsync(plano.Id, 200, versao);
        await DeveSerAsync(velha, HttpStatusCode.Conflict);
        await DeveSerAsync(await _cenario.PrecoPlanoAsync(Guid.CreateVersion7(), 100, versao), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Extras_TrocaTotal_VersaoEAuditoria()
    {
        await _cenario.ExtrasDoProdutoAsync("TARSYSBOT",
            new { tipo = "Limite", item = "MaxInstancias", precoUnitario = 5990 },
            new { tipo = "Limite", item = "MaxUsuarios", precoUnitario = 1000 });
        string versao;
        using (var json = await _cenario.ExtrasAsync("TARSYSBOT"))
        {
            json.RootElement.GetProperty("itens").EnumerateArray().Select(i => $"{i.GetProperty("tipo").GetString()} {i.GetProperty("item").GetString()} {i.GetProperty("precoUnitario").GetInt64()}")
                .Should().Equal("Limite MaxInstancias 5990", "Limite MaxUsuarios 1000");
            versao = json.RootElement.GetProperty("versao").GetString()!;
        }

        await DeveSerAsync(await _cenario.PutExtrasAsync("TARSYSBOT", [new { tipo = "Modulo", item = "BOT.ATENDIMENTO", precoUnitario = 3990 }], versao),
            HttpStatusCode.NoContent);
        using (var json = await _cenario.ExtrasAsync("TARSYSBOT"))
        {
            json.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("item").GetString())
                .Should().Equal(["BOT.ATENDIMENTO"], "o PUT troca o catálogo inteiro");
        }

        await DeveSerAsync(await _cenario.PutExtrasAsync("TARSYSBOT", [], versao), HttpStatusCode.Conflict);
        (await factory.ConsultarAsync<long>("select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.PrecoExtra'"))
            .Should().BeGreaterThan(0, "gravar extras é auditado");
    }

    [Fact]
    public async Task Extras_ItemForaDoCatalogo_Repetido_Negativo_ProdutoInvalido()
    {
        string? versao;
        using (var json = await _cenario.ExtrasAsync("TARSYSBOT"))
        {
            versao = json.RootElement.TryGetProperty("versao", out var v) ? v.GetString() : null;
        }

        async Task CampoAsync(object[] itens, string campo)
        {
            var resposta = await _cenario.PutExtrasAsync("TARSYSBOT", itens, versao);
            await DeveSerAsync(resposta, HttpStatusCode.BadRequest);
            using var json = await CenarioCobranca.JsonAsync(resposta);
            json.RootElement.GetProperty("errors").TryGetProperty(campo, out _).Should().BeTrue(json.RootElement.ToString());
        }

        await CampoAsync([new { tipo = "Limite", item = "MaxBananas", precoUnitario = 10 }], "itens[0].item");
        await CampoAsync([new { tipo = "Modulo", item = "CRM.FUNIL", precoUnitario = 10 }], "itens[0].item");
        await CampoAsync([new { tipo = "Limite", item = "MaxUsuarios", precoUnitario = 10 }, new { tipo = "Limite", item = "MaxUsuarios", precoUnitario = 20 }],
            "itens[1].item");
        await CampoAsync([new { tipo = "Limite", item = "MaxUsuarios", precoUnitario = -1 }], "itens[0].precoUnitario");
        await DeveSerAsync(await _cenario.Staff.GetAsync("/api/v1/produtos/BACKOFFICE/precos-extras", Ct), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Mensalidade_ExemploDaSpec_249e70()
    {
        await _cenario.ExtrasDoExemploAsync();
        var plano = await _cenario.PlanoComPrecoAsync(14990);
        var empresa = await _cenario.Planos.Identidades.EmpresaAsync();
        var licenca = await _cenario.Planos.LicencaAsync(empresa.Id, plano, new Dictionary<string, int> { ["MaxInstancias"] = 2 });
        await DeveSerAsync(await _cenario.LigarModuloAsync(empresa.Id, "BOT.ATENDIMENTO"), HttpStatusCode.NoContent);

        using var json = await _cenario.MensalidadeAsync(licenca);
        var raiz = json.RootElement;
        raiz.GetProperty("itens").EnumerateArray().Select(i =>
                $"{i.GetProperty("tipo").GetString()}|{i.GetProperty("descricao").GetString()}|{i.GetProperty("quantidade").GetInt32()}|{i.GetProperty("precoUnitario").GetInt64()}|{i.GetProperty("total").GetInt64()}")
            .Should().Equal(
                $"Plano|Plano {plano.Codigo}|1|14990|14990",
                "Extra|Limite extra MaxInstancias|1|5990|5990",
                "Extra|Módulo BOT.ATENDIMENTO|1|3990|3990");
        raiz.GetProperty("total").GetInt64().Should().Be(24970);
        raiz.GetProperty("avisos").GetArrayLength().Should().Be(0);
        raiz.GetProperty("isenta").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Mensalidade_AvisaPlanoSemPrecoEExtraSemPreco_LicencaInexistente404()
    {
        await _cenario.ExtrasDoProdutoAsync("TARSYSBOT", new { tipo = "Modulo", item = "BOT.ATENDIMENTO", precoUnitario = 3990 });
        var plano = await _cenario.PlanoComPrecoAsync(null);
        var empresa = await _cenario.Planos.Identidades.EmpresaAsync();
        var licenca = await _cenario.Planos.LicencaAsync(empresa.Id, plano, new Dictionary<string, int> { ["MaxInstancias"] = 3 });

        using var json = await _cenario.MensalidadeAsync(licenca);
        json.RootElement.GetProperty("avisos").EnumerateArray().Select(a => $"{a.GetProperty("codigo").GetString()} {a.GetProperty("item").GetString()}")
            .Should().BeEquivalentTo("PlanoSemPreco " + plano.Codigo, "ExtraSemPreco MaxInstancias");
        json.RootElement.GetProperty("total").GetInt64().Should().Be(0);

        await DeveSerAsync(await _cenario.Staff.GetAsync($"/api/v1/licencas/{Guid.CreateVersion7()}/mensalidade", Ct), HttpStatusCode.NotFound);
    }
}

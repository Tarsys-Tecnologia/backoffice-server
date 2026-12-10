using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T029 (spec 008, US5, FR-018–FR-020, FR-025): o staff acompanha e corrige as faturas e a isenção.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class FaturasStaffTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonDocument> DeveSerAsync(HttpResponseMessage resposta, HttpStatusCode status)
    {
        resposta.StatusCode.Should().Be(status, await resposta.Content.ReadAsStringAsync(Ct));
        return await CenarioCobranca.JsonAsync(resposta);
    }

    private async Task<JsonDocument> DetalheAsync(Guid faturaId) =>
        await DeveSerAsync(await _cenario.Staff.GetAsync($"/api/v1/faturas/{faturaId}", Ct), HttpStatusCode.OK);

    private async Task<string> VersaoAsync(Guid faturaId)
    {
        using var detalhe = await DetalheAsync(faturaId);
        return detalhe.RootElement.GetProperty("versao").GetString()!;
    }

    private Task<HttpResponseMessage> AcaoAsync(Guid faturaId, string acao, object corpo) =>
        _cenario.Staff.PostAsJsonAsync($"/api/v1/faturas/{faturaId}/{acao}", corpo, Ct);

    private Task<long> AuditoriasDoStaffAsync(Guid faturaId) =>
        factory.ConsultarAsync<long>(
            $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Fatura' and \"EntidadeId\" = '{faturaId}' and \"UsuarioNome\" <> 'sistema'");

    [Fact]
    public async Task Lista_FiltrosPaginacaoEOrdem_EDetalhe()
    {
        var a = await _cenario.PaganteAsync();
        var b = await _cenario.PaganteAsync();

        using (var lista = await DeveSerAsync(await _cenario.Staff.GetAsync($"/api/v1/faturas?empresaId={a.Empresa.Id}&situacao=Aberta", Ct),
            HttpStatusCode.OK))
        {
            lista.RootElement.GetProperty("total").GetInt32().Should().Be(1);
            var item = lista.RootElement.GetProperty("itens")[0];
            item.GetProperty("id").GetGuid().Should().Be(a.Fatura);
            item.GetProperty("empresaCodigo").GetString().Should().Be(a.Empresa.Codigo);
        }

        using (var pagina = await DeveSerAsync(await _cenario.Staff.GetAsync("/api/v1/faturas?produto=TARSYSBOT&tamanho=1&pagina=2", Ct),
            HttpStatusCode.OK))
        {
            pagina.RootElement.GetProperty("itens").GetArrayLength().Should().Be(1);
            pagina.RootElement.GetProperty("total").GetInt32().Should().BeGreaterThanOrEqualTo(2);
        }

        var vencimento = (await _cenario.FaturasAsync(b.Licenca)).Single().Vencimento.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using (var periodo = await DeveSerAsync(
            await _cenario.Staff.GetAsync($"/api/v1/faturas?vencimentoDe={vencimento}&vencimentoAte={vencimento}&empresaId={b.Empresa.Id}", Ct),
            HttpStatusCode.OK))
        {
            periodo.RootElement.GetProperty("total").GetInt32().Should().Be(1);
        }

        (await _cenario.Staff.GetAsync("/api/v1/faturas?situacao=Qualquer", Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _cenario.Staff.GetAsync($"/api/v1/faturas/{Guid.NewGuid()}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        using var detalhe = await DetalheAsync(a.Fatura);
        detalhe.RootElement.GetProperty("itens").GetArrayLength().Should().Be(1);
        detalhe.RootElement.GetProperty("cobrancas").GetArrayLength().Should().Be(0);
        detalhe.RootElement.GetProperty("pagamentos").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Baixar_ObservacaoObrigatoria_CancelaACobrancaPendente_ReativaPorInadimplencia_Auditado()
    {
        var pagante = await _cenario.PaganteAsync();
        var vencimento = (await _cenario.FaturasAsync(pagante.Licenca)).Single().Vencimento;
        var order = await _cenario.PixAsync(pagante);
        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));
        await _cenario.EtapaAsync(new SuspenderInadimplentesCommand(CenarioCobranca.MeioDia(vencimento.AddDays(8))));
        var versao = await VersaoAsync(pagante.Fatura);

        using (var erro = await DeveSerAsync(await AcaoAsync(pagante.Fatura, "baixar", new { pagoEm = DateTimeOffset.UtcNow, observacao = "", versao }),
            HttpStatusCode.BadRequest))
        {
            erro.RootElement.GetProperty("errors").TryGetProperty("observacao", out _).Should().BeTrue();
        }

        (await AcaoAsync(pagante.Fatura, "baixar", new { pagoEm = DateTimeOffset.UtcNow, observacao = "Pix direto na conta", versao }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Paga");
        (await _cenario.SituacaoCobrancaAsync(order)).Should().Be("Cancelada");
        _cenario.Gateway.Canceladas.Should().Contain(order);
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Ativa -");
        (await AuditoriasDoStaffAsync(pagante.Fatura)).Should().BeGreaterThan(0L);
        using var detalhe = await DetalheAsync(pagante.Fatura);
        detalhe.RootElement.GetProperty("pagamentos")[0].GetProperty("forma").GetString().Should().Be("Manual");
    }

    [Fact]
    public async Task Prorrogar_DataPassada400_ContaDaNovaData()
    {
        var pagante = await _cenario.PaganteAsync();
        var versao = await VersaoAsync(pagante.Fatura);
        var ontem = CenarioCobranca.Hoje().AddDays(-1);

        (await AcaoAsync(pagante.Fatura, "prorrogar", new { vencimento = ontem, motivo = "Pedido do cliente", versao }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var nova = CenarioCobranca.Hoje().AddDays(20);
        (await AcaoAsync(pagante.Fatura, "prorrogar", new { vencimento = nova, motivo = "Pedido do cliente", versao }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var detalhe = await DetalheAsync(pagante.Fatura);
        detalhe.RootElement.GetProperty("vencimento").GetString().Should().Be(nova.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        detalhe.RootElement.GetProperty("motivoProrrogacao").GetString().Should().Be("Pedido do cliente");
    }

    [Fact]
    public async Task Cancelar_FinalDa409_VersaoVelha409()
    {
        var pagante = await _cenario.PaganteAsync();
        var versao = await VersaoAsync(pagante.Fatura);

        (await AcaoAsync(pagante.Fatura, "cancelar", new { motivo = "Cobrança indevida", versao = "1" }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict, "versão velha");
        (await AcaoAsync(pagante.Fatura, "cancelar", new { motivo = "Cobrança indevida", versao }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Cancelada");

        var novaVersao = await VersaoAsync(pagante.Fatura);
        (await AcaoAsync(pagante.Fatura, "baixar", new { pagoEm = DateTimeOffset.UtcNow, observacao = "Pix direto", versao = novaVersao }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await AcaoAsync(pagante.Fatura, "prorrogar", new { vencimento = CenarioCobranca.Hoje().AddDays(5), motivo = "Outra", versao = novaVersao }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await _cenario.Staff.PostAsJsonAsync($"/api/v1/faturas/{pagante.Fatura}/apagar", new { }, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Isencao_ImpedeAGeracaoAteAData_RemoverVoltaACobrar_NoDetalheDaEmpresa()
    {
        var pagante = await _cenario.PaganteAsync();
        var (_, proximo) = await _cenario.CicloAsync(pagante.Licenca);
        var ate = proximo!.Value.AddDays(1);

        (await _cenario.Staff.PutAsJsonAsync($"/api/v1/licencas/{pagante.Licenca}/isencao", new { motivo = "x" }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _cenario.Staff.PutAsJsonAsync($"/api/v1/licencas/{Guid.NewGuid()}/isencao", new { motivo = "Parceiro piloto" }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _cenario.Staff.PutAsJsonAsync($"/api/v1/licencas/{pagante.Licenca}/isencao", new { motivo = "Parceiro piloto", ate }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        using (var empresa = await DeveSerAsync(await _cenario.Staff.GetAsync($"/api/v1/empresas/{pagante.Empresa.Id}", Ct), HttpStatusCode.OK))
        {
            var licenca = empresa.RootElement.GetProperty("licencas").EnumerateArray().Single(l => l.GetProperty("id").GetGuid() == pagante.Licenca);
            licenca.GetProperty("isenta").GetBoolean().Should().BeTrue();
            licenca.GetProperty("isentaAte").GetString().Should().Be(ate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            licenca.GetProperty("proximoVencimento").GetString().Should().Be(proximo.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            licenca.GetProperty("motivoSuspensao").ValueKind.Should().Be(JsonValueKind.Null);
        }

        await _cenario.EtapaAsync(new GerarFaturasDoDiaCommand(CenarioCobranca.MeioDia(proximo.Value.AddDays(-5))));
        (await _cenario.FaturasAsync(pagante.Licenca)).Should().HaveCount(1, "isenta não gera");

        (await _cenario.Staff.DeleteAsync($"/api/v1/licencas/{pagante.Licenca}/isencao", Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var (_, seguinte) = await _cenario.CicloAsync(pagante.Licenca);
        await _cenario.EtapaAsync(new GerarFaturasDoDiaCommand(CenarioCobranca.MeioDia(seguinte!.Value.AddDays(-5))));
        (await _cenario.FaturasAsync(pagante.Licenca)).Should().HaveCount(2, "sem isenção volta a cobrar no ciclo seguinte");
        (await factory.ConsultarAsync<long>(
            $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Licenca' and \"EntidadeId\" = '{pagante.Licenca}' and \"UsuarioNome\" <> 'sistema'"))
            .Should().BeGreaterThan(1L);
    }
}

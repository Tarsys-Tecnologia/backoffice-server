using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Planos;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>
/// T032 (spec 008, FR-026, SC-001): o "Pronto quando" de ponta a ponta com o gateway simulado, como no quickstart.
/// Preço no plano BOT_INICIAL e no extra MaxInstancias; a licença do piloto (um número a mais) gera a fatura do ciclo com
/// dois itens; o Administrador paga com Pix e a fatura fica Paga. Em outra empresa a fatura vence, passa a tolerância, a
/// licença fica Suspensa (o receptor do Bot recebe o evento e a configuração mostra Suspensa) e a baixa do staff a reativa.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProntoQuandoCobrancaTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static bool EventoDoBot(WebhookRecebido r, Guid empresaId)
    {
        var corpo = JsonNode.Parse(r.Corpo);
        return r.Url.Host == BackofficeFactory.HostBot
            && corpo?["eventType"]?.GetValue<string>() == "ConfiguracaoTenantAlterada"
            && corpo["tenantId"]?.GetValue<string>() == empresaId.ToString();
    }

    [Fact]
    public async Task PrecoFaturaPixPago_E_VencidaSuspensaBaixaReativa()
    {
        // 1. O staff põe preço no BOT_INICIAL (R$ 149,90) e no extra MaxInstancias (R$ 59,90 por número).
        var botInicial = await _cenario.Planos.PlanoAsync("TARSYSBOT", CenarioCobranca.ModulosBotInicial,
            new Dictionary<string, int> { ["MaxInstancias"] = 1 }, CenarioPlanos.CodigoNovo("BOT_INICIAL"));
        (await _cenario.PrecoPlanoAsync(botInicial.Id, 14990, await _cenario.Planos.VersaoPlanoAsync(botInicial.Id)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await _cenario.ExtrasDoProdutoAsync("TARSYSBOT", new { tipo = "Limite", item = "MaxInstancias", precoUnitario = 5990 });

        // 2. A licença do Bot do piloto, com um número a mais, gera a fatura do ciclo com dois itens.
        var piloto = await _cenario.EmpresaAsync();
        var admin = await _cenario.AdministradorAsync(piloto);
        var licenca = await _cenario.LicencaAtivaAsync(piloto.Id, botInicial, new Dictionary<string, int> { ["MaxInstancias"] = 2 });
        var (_, proximo) = await _cenario.CicloAsync(licenca);
        await _cenario.EtapaAsync(new GerarFaturasDoDiaCommand(CenarioCobranca.MeioDia(proximo!.Value.AddDays(-5))));
        var ciclo = (await _cenario.FaturasAsync(licenca)).Single(f => f.Vencimento == proximo.Value);
        ciclo.Total.Should().Be(14990 + 5990);
        (await _cenario.ItensAsync(ciclo.Id)).Should().Equal($"Plano {botInicial.Codigo}|1|14990|14990", "Limite extra MaxInstancias|1|5990|5990");

        // 3. O Administrador pede o Pix e o simulador avisa o pagamento: fatura Paga.
        var pagante = new CenarioCobranca.Pagante(piloto, admin, await _cenario.MinhaEmpresa.ClienteAsync(admin), licenca, ciclo.Id, ciclo.Total);
        var order = await _cenario.PixAsync(pagante);
        _cenario.Gateway.Pagar(order);
        (await _cenario.AvisoAsync(order)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _cenario.SituacaoFaturaAsync(ciclo.Id)).Should().Be("Paga");

        // 4. Em outra empresa a fatura vence e passa a tolerância: licença Suspensa, evento ao Bot, configuração Suspensa.
        var outra = await _cenario.PaganteAsync();
        var vencimento = (await _cenario.FaturasAsync(outra.Licenca)).Single().Vencimento;
        var antes = factory.Receptor.Recebidos.Where(r => EventoDoBot(r, outra.Empresa.Id)).Select(r => r.Corpo).ToHashSet();
        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));
        await _cenario.EtapaAsync(new SuspenderInadimplentesCommand(CenarioCobranca.MeioDia(vencimento.AddDays(8))));
        (await _cenario.StatusLicencaAsync(outra.Licenca)).Should().Be("Suspensa Inadimplencia");
        var aviso = await factory.Receptor.EsperarAsync(r => EventoDoBot(r, outra.Empresa.Id) && !antes.Contains(r.Corpo), Ct);
        aviso.AssinaturaValida(BackofficeFactory.SegredoBotTeste).Should().BeTrue();
        using (var configuracao = await _cenario.Planos.ConfiguracaoAsync(outra.Empresa.Id, "TARSYSBOT"))
        {
            configuracao.RootElement.GetProperty("licenca").GetProperty("status").GetString().Should().Be("Suspensa");
        }

        // 5. A baixa manual do staff reativa a licença.
        string versao;
        using (var detalhe = await CenarioCobranca.JsonAsync(await _cenario.Staff.GetAsync($"/api/v1/faturas/{outra.Fatura}", Ct)))
        {
            versao = detalhe.RootElement.GetProperty("versao").GetString()!;
        }

        (await _cenario.Staff.PostAsJsonAsync($"/api/v1/faturas/{outra.Fatura}/baixar",
            new { pagoEm = DateTimeOffset.UtcNow, observacao = "Pago por transferência", versao }, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _cenario.StatusLicencaAsync(outra.Licenca)).Should().Be("Ativa -");
        using (var configuracao = await _cenario.Planos.ConfiguracaoAsync(outra.Empresa.Id, "TARSYSBOT"))
        {
            configuracao.RootElement.GetProperty("licenca").GetProperty("status").GetString().Should().Be("Ativa");
        }
    }
}

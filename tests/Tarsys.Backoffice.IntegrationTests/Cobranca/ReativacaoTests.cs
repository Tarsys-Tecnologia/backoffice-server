using System.Net;
using AwesomeAssertions;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T026 (spec 008, US4, FR-016, FR-017, FR-022, Q6): o pagamento reativa a suspensão por inadimplência.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ReativacaoTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Licença paga com a primeira fatura vencida e a licença suspensa por inadimplência.</summary>
    private async Task<(CenarioCobranca.Pagante Pagante, DateOnly Vencimento)> SuspensaAsync()
    {
        var pagante = await _cenario.PaganteAsync();
        var vencimento = (await _cenario.FaturasAsync(pagante.Licenca)).Single().Vencimento;
        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));
        await _cenario.EtapaAsync(new SuspenderInadimplentesCommand(CenarioCobranca.MeioDia(vencimento.AddDays(8))));
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Suspensa Inadimplencia");
        return (pagante, vencimento);
    }

    private async Task PagarAsync(CenarioCobranca.Pagante pagante, Guid faturaId)
    {
        var order = await _cenario.PixAsync(pagante with { Fatura = faturaId });
        _cenario.Gateway.Pagar(order);
        (await _cenario.AvisoAsync(order)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _cenario.SituacaoFaturaAsync(faturaId)).Should().Be("Paga");
    }

    [Fact]
    public async Task PagarAUnicaVencida_Reativa_ComEvento()
    {
        var (pagante, _) = await SuspensaAsync();
        var eventos = await _cenario.Planos.EventosAsync(pagante.Empresa.Id, "TARSYSBOT");

        await PagarAsync(pagante, pagante.Fatura);

        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Ativa -");
        (await _cenario.Planos.EventosAsync(pagante.Empresa.Id, "TARSYSBOT")).Should().Be(eventos + 1);
    }

    [Fact]
    public async Task ComOutraVencida_NaoReativa()
    {
        var pagante = await _cenario.PaganteAsync();
        var (_, proximo) = await _cenario.CicloAsync(pagante.Licenca);
        await _cenario.EtapaAsync(new GerarFaturasDoDiaCommand(CenarioCobranca.MeioDia(proximo!.Value.AddDays(-5))));
        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(proximo.Value.AddDays(1))));
        await _cenario.EtapaAsync(new SuspenderInadimplentesCommand(CenarioCobranca.MeioDia(proximo.Value.AddDays(1))));
        (await _cenario.FaturasAsync(pagante.Licenca)).Select(f => f.Situacao).Should().Equal("Vencida", "Vencida");

        await PagarAsync(pagante, pagante.Fatura);

        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Suspensa Inadimplencia");
    }

    [Fact]
    public async Task SuspensaPeloStaff_NaoVoltaComOPagamento()
    {
        var pagante = await _cenario.PaganteAsync();
        (await _cenario.AcaoLicencaAsync(pagante.Licenca, "suspender")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await PagarAsync(pagante, pagante.Fatura);

        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Suspensa Staff");
    }

    [Fact]
    public async Task Reativada_SegueODiaOriginal_SemCobrarOsMesesSuspensos()
    {
        var (pagante, _) = await SuspensaAsync();
        var (dia, _) = await _cenario.CicloAsync(pagante.Licenca);
        // Suspensão longa: a fatura vencida é de quatro meses atrás e o próximo vencimento ficou três meses para trás.
        var hoje = CenarioCobranca.Hoje();
        var (inicio, atrasado) = (hoje.AddMonths(-4), hoje.AddMonths(-3));
        await factory.ConsultarAsync<int>($"""
            update gestao."Fatura" set "CicloInicio" = '{inicio:yyyy-MM-dd}', "CicloFim" = '{atrasado.AddDays(-1):yyyy-MM-dd}',
                "Vencimento" = '{inicio.AddDays(3):yyyy-MM-dd}' where "Id" = '{pagante.Fatura}' returning 1
            """);
        await factory.ConsultarAsync<int>(
            $"update gestao.\"Licenca\" set \"ProximoVencimento\" = '{atrasado:yyyy-MM-dd}' where \"Id\" = '{pagante.Licenca}' returning 1");

        await PagarAsync(pagante, pagante.Fatura);

        var (diaDepois, proximo) = await _cenario.CicloAsync(pagante.Licenca);
        diaDepois.Should().Be(dia);
        proximo!.Value.Should().BeOnOrAfter(hoje).And.Be(Ciclos.Proximo(dia!.Value, hoje.AddDays(-1)));
        (await _cenario.FaturasAsync(pagante.Licenca)).Should().HaveCount(1, "os meses suspensos não viram fatura");
    }

    [Fact]
    public async Task GetEmpresa_MostraFaturaVencidaESuspensaoPrevista_AoAdministradorEAoGerente()
    {
        var pagante = await _cenario.PaganteAsync();
        var vencimento = (await _cenario.FaturasAsync(pagante.Licenca)).Single().Vencimento;
        var gerente = await _cenario.Planos.Identidades.AcessoAsync(pagante.Empresa, Cargo.Gerente, unidades: [pagante.Empresa.Loja1]);

        using (var antes = await LerEmpresaAsync(await _cenario.MinhaEmpresa.ClienteAsync(pagante.Admin)))
        {
            var cobranca = antes.RootElement.GetProperty("produtos")[0].GetProperty("cobranca");
            cobranca.GetProperty("faturaVencida").GetBoolean().Should().BeFalse();
            cobranca.GetProperty("suspensaoPrevistaEm").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        }

        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));

        foreach (var acesso in new[] { pagante.Admin, gerente })
        {
            using var depois = await LerEmpresaAsync(await _cenario.MinhaEmpresa.ClienteAsync(acesso));
            var cobranca = depois.RootElement.GetProperty("produtos")[0].GetProperty("cobranca");
            cobranca.GetProperty("faturaVencida").GetBoolean().Should().BeTrue();
            cobranca.GetProperty("suspensaoPrevistaEm").GetString().Should().Be(vencimento.AddDays(8).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            cobranca.TryGetProperty("total", out _).Should().BeFalse("o aviso não traz valores");
        }
    }

    private static async Task<System.Text.Json.JsonDocument> LerEmpresaAsync(HttpClient cliente)
    {
        var resposta = await cliente.GetAsync("/api/v1/empresa", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        return await CenarioCobranca.JsonAsync(resposta);
    }
}

using AwesomeAssertions;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T025 (spec 008, US4, FR-014, FR-015, SC-004): vencida, lembretes e suspensão por inadimplência.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class InadimplenciaTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(CenarioCobranca.Pagante Pagante, DateOnly Vencimento)> VencendoAsync()
    {
        var pagante = await _cenario.PaganteAsync();
        return (pagante, (await _cenario.FaturasAsync(pagante.Licenca)).Single().Vencimento);
    }

    private Task<int> SuspenderAsync(DateTimeOffset agora) => _cenario.EtapaAsync(new SuspenderInadimplentesCommand(agora));

    [Fact]
    public async Task Vencida_LembretesD1eD3UmaVezCada()
    {
        var (pagante, vencimento) = await VencendoAsync();

        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento)));
        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Aberta", "no dia do vencimento ainda não venceu");

        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));
        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Vencida");

        await _cenario.EtapaAsync(new EnviarLembretesCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));
        (await _cenario.LembretesAsync(pagante.Fatura)).Should().Be((int)Lembrete.Vencida);
        await _cenario.EtapaAsync(new EnviarLembretesCommand(CenarioCobranca.MeioDia(vencimento.AddDays(2))));
        (await _cenario.LembretesAsync(pagante.Fatura)).Should().Be((int)Lembrete.Vencida, "o D+1 vai uma vez só");

        await _cenario.EtapaAsync(new EnviarLembretesCommand(CenarioCobranca.MeioDia(vencimento.AddDays(3))));
        (await _cenario.LembretesAsync(pagante.Fatura)).Should().Be((int)(Lembrete.Vencida | Lembrete.Dias));
        await _cenario.EtapaAsync(new EnviarLembretesCommand(CenarioCobranca.MeioDia(vencimento.AddDays(4))));
        (await _cenario.LembretesAsync(pagante.Fatura)).Should().Be((int)(Lembrete.Vencida | Lembrete.Dias));

        (await factory.Mailpit.AguardarMensagemParaAsync($"{pagante.Admin.Usuario}@exemplo.test", ModelosEmailCobranca.AssuntoLembrete,
            TimeSpan.FromSeconds(15), Ct)).Should().NotBeNull();
    }

    [Fact]
    public async Task NoDiaVencimentoMais7NaoSuspende_NoSeguinteSuspende_ComEventoEmailEAuditoriaDoSistema()
    {
        var (pagante, vencimento) = await VencendoAsync();
        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));
        var eventos = await _cenario.Planos.EventosAsync(pagante.Empresa.Id, "TARSYSBOT");

        await SuspenderAsync(CenarioCobranca.MeioDia(vencimento.AddDays(7)));
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Ativa -");

        await SuspenderAsync(CenarioCobranca.MeioDia(vencimento.AddDays(8)));
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Suspensa Inadimplencia");
        (await _cenario.Planos.EventosAsync(pagante.Empresa.Id, "TARSYSBOT")).Should().Be(eventos + 1);
        using (var configuracao = await _cenario.Planos.ConfiguracaoAsync(pagante.Empresa.Id, "TARSYSBOT"))
        {
            configuracao.RootElement.GetProperty("licenca").GetProperty("status").GetString().Should().Be("Suspensa");
        }

        (await factory.ConsultarAsync<long>($"""
            select count(*) from comum."Auditoria" where "Entidade" = 'Gestao.Licenca' and "EntidadeId" = '{pagante.Licenca}' and "UsuarioNome" = 'sistema'
            """)).Should().BeGreaterThan(0L, "a suspensão é ação do sistema");
        (await factory.Mailpit.AguardarMensagemParaAsync($"{pagante.Admin.Usuario}@exemplo.test", ModelosEmailCobranca.AssuntoSuspensa,
            TimeSpan.FromSeconds(15), Ct)).Should().NotBeNull();

        await SuspenderAsync(CenarioCobranca.MeioDia(vencimento.AddDays(9)));
        (await _cenario.Planos.EventosAsync(pagante.Empresa.Id, "TARSYSBOT")).Should().Be(eventos + 1, "já suspensa não muda");
    }

    [Fact]
    public async Task ToleranciaDaEmpresa_VenceADoSistema()
    {
        var (pagante, vencimento) = await VencendoAsync();
        await _cenario.ParametroDaEmpresaAsync(Faturamento.Tolerancia, pagante.Empresa.Id, 2);
        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));

        await SuspenderAsync(CenarioCobranca.MeioDia(vencimento.AddDays(2)));
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Ativa -");
        await SuspenderAsync(CenarioCobranca.MeioDia(vencimento.AddDays(3)));
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Suspensa Inadimplencia");
    }

    [Fact]
    public async Task Prorrogada_ContaDaNovaData()
    {
        var (pagante, vencimento) = await VencendoAsync();
        await factory.ConsultarAsync<int>(
            $"update gestao.\"Fatura\" set \"Vencimento\" = '{vencimento.AddDays(5):yyyy-MM-dd}' where \"Id\" = '{pagante.Fatura}' returning 1");

        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));
        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Aberta");
        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(6))));
        await SuspenderAsync(CenarioCobranca.MeioDia(vencimento.AddDays(8)));
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Ativa -");
        await SuspenderAsync(CenarioCobranca.MeioDia(vencimento.AddDays(13)));
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Suspensa Inadimplencia");
    }

    [Fact]
    public async Task FusoDaEmpresa_NasBordas()
    {
        var (pagante, vencimento) = await VencendoAsync();
        var diaDaSuspensao = vencimento.AddDays(8).ToDateTime(TimeOnly.MinValue);

        // 02:00 UTC = 23:00 do dia anterior em São Paulo: ainda não é o dia da suspensão nem o dia seguinte ao vencimento.
        await _cenario.EtapaAsync(new MarcarVencidasCommand(new DateTimeOffset(vencimento.AddDays(1).ToDateTime(new TimeOnly(2, 0)), TimeSpan.Zero)));
        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Aberta");
        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));

        await SuspenderAsync(new DateTimeOffset(diaDaSuspensao.AddHours(2), TimeSpan.Zero));
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Ativa -");
        await SuspenderAsync(new DateTimeOffset(diaDaSuspensao.AddHours(4), TimeSpan.Zero));
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Suspensa Inadimplencia");
    }

    [Fact]
    public async Task CanceladaNaoMuda()
    {
        var (pagante, vencimento) = await VencendoAsync();
        await _cenario.EtapaAsync(new MarcarVencidasCommand(CenarioCobranca.MeioDia(vencimento.AddDays(1))));
        (await _cenario.AcaoLicencaAsync(pagante.Licenca, "cancelar")).StatusCode.Should().Be(System.Net.HttpStatusCode.NoContent);

        await SuspenderAsync(CenarioCobranca.MeioDia(vencimento.AddDays(8)));
        (await _cenario.StatusLicencaAsync(pagante.Licenca)).Should().Be("Cancelada -");
    }
}

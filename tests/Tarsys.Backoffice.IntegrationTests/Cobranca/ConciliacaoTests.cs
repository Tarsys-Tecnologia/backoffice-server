using AwesomeAssertions;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T023 (spec 008, US3, FR-012): a conciliação dá baixa no que foi pago sem aviso e fecha o que expirou.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ConciliacaoTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    private Task<bool> ConciliarAsync() =>
        _cenario.ExecutarAsync(new ConciliarCobrancasCommand(DateTimeOffset.UtcNow)).ContinueWith(t => t.Result.IsSuccess, TaskScheduler.Default);

    [Fact]
    public async Task PagaSemAviso_ViraPagamento_ExpiradaNoGatewayViraExpirada()
    {
        var paga = await _cenario.PaganteAsync();
        var orderPaga = await _cenario.PixAsync(paga);
        _cenario.Gateway.Pagar(orderPaga);
        var expirada = await _cenario.PaganteAsync();
        var orderExpirada = await _cenario.PixAsync(expirada);
        _cenario.Gateway.Expirar(orderExpirada);

        (await ConciliarAsync()).Should().BeTrue();

        (await _cenario.SituacaoFaturaAsync(paga.Fatura)).Should().Be("Paga");
        (await _cenario.SituacaoCobrancaAsync(orderExpirada)).Should().Be("Expirada");
        (await _cenario.SituacaoFaturaAsync(expirada.Fatura)).Should().Be("Aberta");
    }

    [Fact]
    public async Task GatewayFalhando_NaoDerrubaOCiclo()
    {
        var pagante = await _cenario.PaganteAsync();
        var order = await _cenario.PixAsync(pagante);
        _cenario.Gateway.Pagar(order);
        _cenario.Gateway.Indisponivel = true;
        try
        {
            (await ConciliarAsync()).Should().BeTrue();
        }
        finally
        {
            _cenario.Gateway.Indisponivel = false;
        }

        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Aberta");
        (await ConciliarAsync()).Should().BeTrue();
        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Paga", "no ciclo seguinte o gateway responde");
    }
}

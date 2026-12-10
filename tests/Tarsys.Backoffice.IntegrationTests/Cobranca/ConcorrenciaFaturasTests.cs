using AwesomeAssertions;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T019 (spec 008, US2, SC-002): duas gerações ao mesmo tempo produzem uma fatura por licença e ciclo.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ConcorrenciaFaturasTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    [Fact]
    public async Task DuasGeracoesEmParalelo_UmaFaturaPorCiclo()
    {
        var plano = await _cenario.PlanoComPrecoAsync(14990);
        var empresa = await _cenario.EmpresaAsync();
        var licenca = await _cenario.LicencaAtivaAsync(empresa.Id, plano);
        var (_, proximo) = await _cenario.CicloAsync(licenca);
        var agora = CenarioCobranca.MeioDia(proximo!.Value.AddDays(-5));

        var resultados = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => _cenario.ExecutarAsync(new GerarFaturasDoDiaCommand(agora))));

        resultados.Should().OnlyContain(r => r.IsSuccess, "quem não pega a trava pula a etapa sem erro");
        (await _cenario.FaturasAsync(licenca)).Count(f => f.CicloInicio == proximo).Should().Be(1);
    }
}

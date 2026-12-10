using System.Net;
using AwesomeAssertions;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Planos;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T018 (spec 008, US2, FR-006, FR-008, Q5, Q6): o processo diário gera a fatura do ciclo na data de geração.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class GeracaoFaturasTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task DeveSerAsync(HttpResponseMessage resposta, HttpStatusCode status) =>
        resposta.StatusCode.Should().Be(status, await resposta.Content.ReadAsStringAsync(Ct));

    private async Task GerarEmAsync(DateOnly dia) =>
        (await _cenario.ExecutarAsync(new GerarFaturasDoDiaCommand(CenarioCobranca.MeioDia(dia)))).IsSuccess.Should().BeTrue();

    /// <summary>Licença Ativa paga criada hoje: a primeira fatura já existe e o próximo vencimento é o mesmo dia no mês seguinte.</summary>
    private async Task<(Guid Licenca, DateOnly Proximo, CenarioPlanos.PlanoTeste Plano, Identidades.EmpresaTeste Empresa)> LicencaPagaAsync(long preco = 14990)
    {
        var plano = await _cenario.PlanoComPrecoAsync(preco);
        var empresa = await _cenario.EmpresaAsync();
        var licenca = await _cenario.LicencaAtivaAsync(empresa.Id, plano);
        var (_, proximo) = await _cenario.CicloAsync(licenca);
        return (licenca, proximo!.Value, plano, empresa);
    }

    [Fact]
    public async Task GeraNaDataDeGeracao_AvancaOCiclo_RodarDeNovoNaoDuplica_PrecoNovoNaoMudaAFatura()
    {
        var (licenca, proximo, plano, _) = await LicencaPagaAsync();

        await GerarEmAsync(proximo.AddDays(-6));
        (await _cenario.FaturasAsync(licenca)).Should().HaveCount(1, "antes da antecedência de 5 dias não gera");

        await GerarEmAsync(proximo.AddDays(-5));
        var seguinte = Ciclos.Seguinte(proximo.Day, proximo);
        var faturas = await _cenario.FaturasAsync(licenca);
        faturas.Should().HaveCount(2);
        faturas[1].Should().Be(faturas[1] with
        {
            Situacao = "Aberta",
            CicloInicio = proximo,
            CicloFim = seguinte.AddDays(-1),
            Vencimento = proximo,
            Total = 14990,
        });
        (await _cenario.CicloAsync(licenca)).Proximo.Should().Be(seguinte);

        await GerarEmAsync(proximo.AddDays(-5));
        await GerarEmAsync(proximo.AddDays(-4));
        (await _cenario.FaturasAsync(licenca)).Should().HaveCount(2, "rodar de novo não duplica");

        await DeveSerAsync(await _cenario.PrecoPlanoAsync(plano.Id, 19990, await _cenario.Planos.VersaoPlanoAsync(plano.Id)), HttpStatusCode.NoContent);
        (await _cenario.FaturasAsync(licenca))[1].Total.Should().Be(14990, "a fatura gerada fica congelada (Q5)");
        (await _cenario.ItensAsync(faturas[1].Id)).Should().Equal($"Plano {plano.Codigo}|1|14990|14990");
    }

    [Fact]
    public async Task AntecedenciaDaEmpresa_VenceADoSistema()
    {
        var (licenca, proximo, _, empresa) = await LicencaPagaAsync();
        await _cenario.ParametroDaEmpresaAsync("cobranca.antecedenciaDias", empresa.Id, 10);

        await GerarEmAsync(proximo.AddDays(-10));

        (await _cenario.FaturasAsync(licenca)).Should().HaveCount(2);
    }

    [Fact]
    public async Task SuspensaCanceladaEEmpresaDesativada_NaoGeram()
    {
        var suspensa = await LicencaPagaAsync();
        await DeveSerAsync(await _cenario.AcaoLicencaAsync(suspensa.Licenca, "suspender"), HttpStatusCode.NoContent);
        var cancelada = await LicencaPagaAsync();
        await DeveSerAsync(await _cenario.AcaoLicencaAsync(cancelada.Licenca, "cancelar"), HttpStatusCode.NoContent);
        var desativada = await LicencaPagaAsync();
        await DeveSerAsync(await _cenario.Staff.PostAsync($"/api/v1/empresas/{desativada.Empresa.Id}/desativar", null, Ct), HttpStatusCode.NoContent);

        foreach (var caso in new[] { suspensa, cancelada, desativada })
        {
            await GerarEmAsync(caso.Proximo.AddDays(-5));
            (await _cenario.FaturasAsync(caso.Licenca)).Should().HaveCount(1, "só a primeira fatura, da ativação");
        }
    }

    [Fact]
    public async Task LicencaIniciadaPeloStaff_GeraAPrimeiraNaDataDeGeracao()
    {
        var plano = await _cenario.PlanoComPrecoAsync(null);
        var empresa = await _cenario.EmpresaAsync();
        var licenca = await _cenario.LicencaAtivaAsync(empresa.Id, plano);
        await DeveSerAsync(await _cenario.PrecoPlanoAsync(plano.Id, 5000, await _cenario.Planos.VersaoPlanoAsync(plano.Id)), HttpStatusCode.NoContent);
        var primeiro = CenarioCobranca.Hoje().AddDays(20);
        await DeveSerAsync(await _cenario.Staff.PostAsync($"/api/v1/licencas/{licenca}/cobranca/iniciar",
            System.Net.Http.Json.JsonContent.Create(new { primeiroVencimento = primeiro }), Ct), HttpStatusCode.NoContent);

        await GerarEmAsync(primeiro.AddDays(-5));

        var fatura = (await _cenario.FaturasAsync(licenca)).Should().ContainSingle().Subject;
        fatura.Vencimento.Should().Be(primeiro);
        fatura.Total.Should().Be(5000);
    }
}

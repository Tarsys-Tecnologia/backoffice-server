using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T017 (spec 008, US2, FR-005, FR-027, R12, R17): ativação paga gera a primeira fatura e exige documento.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class AtivacaoPagaTests(BackofficeFactory factory)
{
    public const string AssuntoFaturaDisponivel = "Sua fatura Tarsys está disponível";

    private readonly CenarioCobranca _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task DeveSerAsync(HttpResponseMessage resposta, HttpStatusCode status) =>
        resposta.StatusCode.Should().Be(status, await resposta.Content.ReadAsStringAsync(Ct));

    private static async Task ErroDocumentoAsync(HttpResponseMessage resposta)
    {
        await DeveSerAsync(resposta, HttpStatusCode.UnprocessableEntity);
        using var json = await CenarioCobranca.JsonAsync(resposta);
        json.RootElement.GetProperty("code").GetString().Should().Be("REGRA_NEGOCIO");
        json.RootElement.GetProperty("errors").TryGetProperty("documento", out _).Should().BeTrue(json.RootElement.ToString());
    }

    [Fact]
    public async Task CriarAtiva_ComPreco_GeraPrimeiraFaturaEmHojeMais3_CicloEEmail()
    {
        var plano = await _cenario.PlanoComPrecoAsync(14990);
        var empresa = await _cenario.EmpresaAsync();
        var admin = await _cenario.AdministradorAsync(empresa);
        var hoje = CenarioCobranca.Hoje();

        var licenca = await _cenario.LicencaAtivaAsync(empresa.Id, plano);

        var proximo = Ciclos.Proximo(hoje.Day, hoje);
        var faturas = await _cenario.FaturasAsync(licenca);
        faturas.Should().ContainSingle();
        faturas[0].Should().Be(faturas[0] with
        {
            Situacao = "Aberta",
            CicloInicio = hoje,
            CicloFim = proximo.AddDays(-1),
            Vencimento = hoje.AddDays(3),
            Total = 14990,
        });
        (await _cenario.ItensAsync(faturas[0].Id)).Should().Equal($"Plano {plano.Codigo}|1|14990|14990");
        (await _cenario.CicloAsync(licenca)).Should().Be((hoje.Day, proximo));

        var email = await factory.Mailpit.AguardarMensagemParaAsync($"{admin.Usuario}@exemplo.test", AssuntoFaturaDisponivel, TimeSpan.FromSeconds(15), Ct);
        email.Should().NotBeNull("o Administrador recebe o aviso de fatura disponível");
        email!.Value.GetProperty("Text").GetString().Should().Contain("149,90").And.Contain(BackofficeFactory.UrlFaturasTeste);
    }

    [Fact]
    public async Task AtivarTrial_ComPreco_GeraFatura_SemDocumento422ENadaMuda()
    {
        var plano = await _cenario.PlanoComPrecoAsync(9990);
        var comDocumento = await _cenario.EmpresaAsync();
        var trial = await _cenario.Planos.LicencaAsync(comDocumento.Id, plano);
        await DeveSerAsync(await _cenario.AcaoLicencaAsync(trial, "ativar"), HttpStatusCode.NoContent);
        (await _cenario.FaturasAsync(trial)).Should().ContainSingle().Which.Total.Should().Be(9990);

        var semDocumento = await _cenario.EmpresaAsync(documento: null);
        var outra = await _cenario.Planos.LicencaAsync(semDocumento.Id, plano);
        await ErroDocumentoAsync(await _cenario.AcaoLicencaAsync(outra, "ativar"));
        (await factory.ConsultarAsync<string>($"select \"Status\" from gestao.\"Licenca\" where \"Id\" = '{outra}'")).Should().Be("Trial");
        (await _cenario.FaturasAsync(outra)).Should().BeEmpty();
    }

    [Fact]
    public async Task CriarAtiva_SemDocumento422_NenhumaLicencaGravada()
    {
        var plano = await _cenario.PlanoComPrecoAsync(9990);
        var empresa = await _cenario.EmpresaAsync(documento: null);

        await ErroDocumentoAsync(await _cenario.PostarLicencaAsync(empresa.Id, plano, "Ativa"));

        (await factory.ConsultarAsync<long>($"select count(*) from gestao.\"Licenca\" where \"EmpresaId\" = '{empresa.Id}'")).Should().Be(0L);
    }

    [Fact]
    public async Task MensalidadeZero_SemFatura_SemCicloESemExigirDocumento()
    {
        var plano = await _cenario.PlanoComPrecoAsync(null);
        var empresa = await _cenario.EmpresaAsync(documento: null);

        var licenca = await _cenario.LicencaAtivaAsync(empresa.Id, plano);

        (await _cenario.FaturasAsync(licenca)).Should().BeEmpty();
        (await _cenario.CicloAsync(licenca)).Should().Be(((int?)null, (DateOnly?)null));
    }

    [Fact]
    public async Task IniciarCobranca_LicencaAntiga_GravaCiclo_409SeJaTem_422SemDocumento()
    {
        var plano = await _cenario.PlanoComPrecoAsync(null);
        var empresa = await _cenario.EmpresaAsync();
        var licenca = await _cenario.LicencaAtivaAsync(empresa.Id, plano);
        await DeveSerAsync(await _cenario.PrecoPlanoAsync(plano.Id, 14990, await _cenario.Planos.VersaoPlanoAsync(plano.Id)), HttpStatusCode.NoContent);
        var primeiro = CenarioCobranca.Hoje().AddDays(10);

        Task<HttpResponseMessage> IniciarAsync(Guid id, DateOnly data) =>
            _cenario.Staff.PostAsJsonAsync($"/api/v1/licencas/{id}/cobranca/iniciar", new { primeiroVencimento = data }, Ct);

        await DeveSerAsync(await IniciarAsync(licenca, primeiro), HttpStatusCode.NoContent);
        (await _cenario.CicloAsync(licenca)).Should().Be((primeiro.Day, primeiro));
        (await _cenario.FaturasAsync(licenca)).Should().BeEmpty("a primeira fatura nasce na data de geração, pelo processo diário");
        await DeveSerAsync(await IniciarAsync(licenca, primeiro), HttpStatusCode.Conflict);
        await DeveSerAsync(await IniciarAsync(Guid.CreateVersion7(), primeiro), HttpStatusCode.NotFound);
        await DeveSerAsync(await IniciarAsync(licenca, CenarioCobranca.Hoje().AddDays(-1)), HttpStatusCode.BadRequest);

        var semDocumento = await _cenario.EmpresaAsync(documento: null);
        var semPreco = await _cenario.PlanoComPrecoAsync(null);
        var antiga = await _cenario.LicencaAtivaAsync(semDocumento.Id, semPreco);
        await DeveSerAsync(await _cenario.PrecoPlanoAsync(semPreco.Id, 100, await _cenario.Planos.VersaoPlanoAsync(semPreco.Id)), HttpStatusCode.NoContent);
        await ErroDocumentoAsync(await IniciarAsync(antiga, primeiro));

        var trial = await _cenario.Planos.LicencaAsync((await _cenario.EmpresaAsync()).Id, plano);
        await DeveSerAsync(await IniciarAsync(trial, primeiro), HttpStatusCode.Conflict);
    }
}

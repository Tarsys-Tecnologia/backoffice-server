using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>
/// T023 (spec 007, US4; FR-011, FR-012, FR-027, R5, R10): exceção de módulo por empresa, por cima do plano, com evento só
/// quando os módulos efetivos mudam.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ExcecoesModuloTests(BackofficeFactory factory)
{
    private static readonly string[] _botInicial = ["BOT.CORE", "BOT.AUTOMACOES"];
    private static readonly string[] _soCoreCrm = ["CRM.CORE"];
    private readonly CenarioPlanos _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Staff => _cenario.Staff;

    private Task<HttpResponseMessage> DefinirAsync(Guid empresaId, string modulo, bool ligado) =>
        Staff.PutAsJsonAsync($"/api/v1/empresas/{empresaId}/modulos/{modulo}", new { ligado }, Ct);

    private Task<HttpResponseMessage> RemoverAsync(Guid empresaId, string modulo) =>
        Staff.DeleteAsync($"/api/v1/empresas/{empresaId}/modulos/{modulo}", Ct);

    private async Task<string[]> ModulosNaConfiguracaoAsync(Guid empresaId)
    {
        using var configuracao = await _cenario.ConfiguracaoAsync(empresaId, "TARSYSBOT");
        return [.. configuracao.RootElement.GetProperty("modulos").EnumerateArray().Select(m => m.GetString()!)];
    }

    private async Task<Dictionary<string, (bool Ligado, string Origem)>> ModulosDaEmpresaAsync(Guid empresaId)
    {
        var resposta = await Staff.GetAsync($"/api/v1/empresas/{empresaId}/modulos?produto=TARSYSBOT", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await CenarioPlanos.JsonAsync(resposta);
        return json.RootElement.EnumerateArray().ToDictionary(
            m => m.GetProperty("codigo").GetString()!,
            m => (m.GetProperty("ligado").GetBoolean(), m.GetProperty("origem").GetString()!));
    }

    private static async Task DeveSer204Async(HttpResponseMessage resposta) =>
        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, await resposta.Content.ReadAsStringAsync(Ct));

    [Fact]
    public async Task LigarForaDoPlano_SoOPilotoVe_TrocarERemoverAvisam_RemoverDeNovoNaoAvisa()
    {
        var plano = await _cenario.PlanoAsync("TARSYSBOT", _botInicial);
        var piloto = await _cenario.EmpresaAsync(plano);
        var outra = await _cenario.EmpresaAsync(plano);
        var eventosPiloto = await _cenario.EventosAsync(piloto.Id, "TARSYSBOT");
        var eventosOutra = await _cenario.EventosAsync(outra.Id, "TARSYSBOT");

        await DeveSer204Async(await DefinirAsync(piloto.Id, "BOT.CAMPANHAS", true));

        (await ModulosNaConfiguracaoAsync(piloto.Id)).Should().Equal("BOT.AUTOMACOES", "BOT.CAMPANHAS", "BOT.CORE");
        (await ModulosNaConfiguracaoAsync(outra.Id)).Should().Equal("BOT.AUTOMACOES", "BOT.CORE");
        (await _cenario.EventosAsync(piloto.Id, "TARSYSBOT")).Should().Be(eventosPiloto + 1);
        (await _cenario.EventosAsync(outra.Id, "TARSYSBOT")).Should().Be(eventosOutra);
        var modulos = await ModulosDaEmpresaAsync(piloto.Id);
        modulos.Keys.Should().BeEquivalentTo(CenarioPlanos.ModulosBot);
        modulos["BOT.CAMPANHAS"].Should().Be((true, "LigadoPorExcecao"));
        modulos["BOT.AUTOMACOES"].Should().Be((true, "Plano"));
        modulos["BOT.CORE"].Should().Be((true, "Plano"));
        modulos["BOT.ATENDIMENTO"].Should().Be((false, "ForaDoPlano"));

        var excecaoId = await factory.ConsultarAsync<Guid>(
            $"select \"Id\" from gestao.\"ModuloEmpresa\" where \"EmpresaId\" = '{piloto.Id}' and \"Modulo\" = 'BOT.CAMPANHAS'");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.ModuloEmpresa' and \"EntidadeId\" = '{excecaoId}'"))
            .Should().BeGreaterThan(0, "a exceção é auditada (FR-027)");

        await DeveSer204Async(await DefinirAsync(piloto.Id, "BOT.CAMPANHAS", true));
        (await _cenario.EventosAsync(piloto.Id, "TARSYSBOT")).Should().Be(eventosPiloto + 1, "o efetivo não mudou");

        await DeveSer204Async(await DefinirAsync(piloto.Id, "BOT.CAMPANHAS", false));
        (await ModulosNaConfiguracaoAsync(piloto.Id)).Should().Equal("BOT.AUTOMACOES", "BOT.CORE");
        (await ModulosDaEmpresaAsync(piloto.Id))["BOT.CAMPANHAS"].Should().Be((false, "DesligadoPorExcecao"));
        (await _cenario.EventosAsync(piloto.Id, "TARSYSBOT")).Should().Be(eventosPiloto + 2);
        (await factory.ConsultarAsync<long>($"select count(*) from gestao.\"ModuloEmpresa\" where \"EmpresaId\" = '{piloto.Id}'"))
            .Should().Be(1, "trocar substitui a exceção");

        await DeveSer204Async(await DefinirAsync(piloto.Id, "BOT.CAMPANHAS", true));
        await DeveSer204Async(await RemoverAsync(piloto.Id, "BOT.CAMPANHAS"));
        (await ModulosNaConfiguracaoAsync(piloto.Id)).Should().Equal("BOT.AUTOMACOES", "BOT.CORE");
        (await ModulosDaEmpresaAsync(piloto.Id))["BOT.CAMPANHAS"].Should().Be((false, "ForaDoPlano"));
        (await _cenario.EventosAsync(piloto.Id, "TARSYSBOT")).Should().Be(eventosPiloto + 4);

        await DeveSer204Async(await RemoverAsync(piloto.Id, "BOT.CAMPANHAS"));
        (await _cenario.EventosAsync(piloto.Id, "TARSYSBOT")).Should().Be(eventosPiloto + 4, "sem exceção, remover não avisa");
    }

    [Fact]
    public async Task DesligarDoPlano_Some_LigarOQueOPlanoJaTemNaoAvisa()
    {
        var plano = await _cenario.PlanoAsync("TARSYSBOT", _botInicial);
        var empresa = await _cenario.EmpresaAsync(plano);
        var eventos = await _cenario.EventosAsync(empresa.Id, "TARSYSBOT");

        await DeveSer204Async(await DefinirAsync(empresa.Id, "BOT.AUTOMACOES", false));
        (await ModulosNaConfiguracaoAsync(empresa.Id)).Should().Equal("BOT.CORE");
        (await ModulosDaEmpresaAsync(empresa.Id))["BOT.AUTOMACOES"].Should().Be((false, "DesligadoPorExcecao"));
        (await _cenario.EventosAsync(empresa.Id, "TARSYSBOT")).Should().Be(eventos + 1);

        await DeveSer204Async(await DefinirAsync(empresa.Id, "BOT.CORE", true));
        (await _cenario.EventosAsync(empresa.Id, "TARSYSBOT")).Should().Be(eventos + 1, "o plano já liga o CORE");
    }

    [Fact]
    public async Task Recusas_CoreDesligado_SemLicenca_ModuloOuEmpresaInexistente()
    {
        var bot = await _cenario.PlanoAsync("TARSYSBOT", _botInicial);
        var crm = await _cenario.PlanoAsync("CRM", _soCoreCrm);
        var comBot = await _cenario.EmpresaAsync(bot);
        var soCrm = await _cenario.EmpresaAsync(crm);

        var core = await DefinirAsync(comBot.Id, "BOT.CORE", false);
        core.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CenarioPlanos.CodigoErroAsync(core)).Should().Be("REGRA_NEGOCIO");

        var semLicenca = await DefinirAsync(soCrm.Id, "BOT.CAMPANHAS", true);
        semLicenca.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CenarioPlanos.CodigoErroAsync(semLicenca)).Should().Be("REGRA_NEGOCIO");
        (await Staff.GetAsync($"/api/v1/empresas/{soCrm.Id}/modulos?produto=TARSYSBOT", Ct)).StatusCode
            .Should().Be(HttpStatusCode.UnprocessableEntity);

        (await DefinirAsync(comBot.Id, "BOT.NAO_EXISTE", true)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var inexistente = Guid.CreateVersion7();
        (await DefinirAsync(inexistente, "BOT.CAMPANHAS", true)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await RemoverAsync(inexistente, "BOT.CAMPANHAS")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Staff.GetAsync($"/api/v1/empresas/{inexistente}/modulos?produto=TARSYSBOT", Ct)).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await Staff.GetAsync($"/api/v1/empresas/{comBot.Id}/modulos?produto=OUTRO", Ct)).StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
        (await factory.ConsultarAsync<long>($"select count(*) from gestao.\"ModuloEmpresa\" where \"EmpresaId\" in ('{comBot.Id}', '{soCrm.Id}')"))
            .Should().Be(0, "nada é gravado nas recusas");
    }
}

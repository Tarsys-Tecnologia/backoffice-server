using System.Net;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>
/// T026 (spec 007, US5; FR-015, FR-016, FR-018, R7, R10): valores de parâmetro no plano e na empresa e a resolução
/// Empresa → Plano → Sistema na configuração e na leitura do staff.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ValoresParametroTests
{
    private static readonly string[] _soCoreBot = ["BOT.CORE"];
    private static readonly string[] _soCoreCrm = ["CRM.CORE"];
    private static readonly string[] _semPlano = ["Sistema", "Empresa"];
    private readonly CenarioPlanos _cenario;
    private readonly CenarioParametros _parametros;

    public ValoresParametroTests(BackofficeFactory factory)
    {
        _cenario = new CenarioPlanos(factory);
        _parametros = new CenarioParametros(_cenario);
    }

    private async Task DeveResolverAsync(Guid empresaId, string chave, int valor, string origem)
    {
        (await _parametros.NaConfiguracaoAsync(empresaId, chave)).GetProperty("valor").GetInt32().Should().Be(valor);
        var resolvido = await _parametros.ResolvidoAsync(empresaId, chave);
        resolvido.GetProperty("valor").GetInt32().Should().Be(valor);
        resolvido.GetProperty("origem").GetString().Should().Be(origem);
    }

    [Fact]
    public async Task PlanoEmpresaSistema_EmCascata_AvisandoQuemMuda_SemVazarEntreEmpresas()
    {
        var plano = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        var piloto = await _cenario.EmpresaAsync(plano);
        var outra = await _cenario.EmpresaAsync(plano);
        var chave = await _parametros.DefinicaoAsync();
        await CenarioParametros.DeveSer204Async(await _parametros.ValorNaEmpresaAsync(chave, outra.Id, 130));
        var eventosPiloto = await _cenario.EventosAsync(piloto.Id, "TARSYSBOT");
        var eventosOutra = await _cenario.EventosAsync(outra.Id, "TARSYSBOT");

        await CenarioParametros.DeveSer204Async(await _parametros.ValorNoPlanoAsync(chave, plano.Id, 120));
        await DeveResolverAsync(piloto.Id, chave, 120, "Plano");
        await DeveResolverAsync(outra.Id, chave, 130, "Empresa");
        (await _cenario.EventosAsync(piloto.Id, "TARSYSBOT")).Should().Be(eventosPiloto + 1);
        (await _cenario.EventosAsync(outra.Id, "TARSYSBOT")).Should().Be(eventosOutra, "a outra tem valor próprio");

        await CenarioParametros.DeveSer204Async(await _parametros.ValorNaEmpresaAsync(chave, piloto.Id, 150));
        await DeveResolverAsync(piloto.Id, chave, 150, "Empresa");
        await DeveResolverAsync(outra.Id, chave, 130, "Empresa");
        (await _cenario.EventosAsync(piloto.Id, "TARSYSBOT")).Should().Be(eventosPiloto + 2);

        await CenarioParametros.DeveSer204Async(await _parametros.RemoverDaEmpresaAsync(chave, piloto.Id));
        await DeveResolverAsync(piloto.Id, chave, 120, "Plano");
        (await _cenario.EventosAsync(piloto.Id, "TARSYSBOT")).Should().Be(eventosPiloto + 3);

        await CenarioParametros.DeveSer204Async(await _parametros.RemoverDoPlanoAsync(chave, plano.Id));
        await DeveResolverAsync(piloto.Id, chave, 100, "Sistema");
        (await _cenario.EventosAsync(piloto.Id, "TARSYSBOT")).Should().Be(eventosPiloto + 4);
        (await _cenario.EventosAsync(outra.Id, "TARSYSBOT")).Should().Be(eventosOutra);

        await CenarioParametros.DeveSer204Async(await _parametros.RemoverDoPlanoAsync(chave, plano.Id));
        await CenarioParametros.DeveSer204Async(await _parametros.RemoverDaEmpresaAsync(chave, piloto.Id));
        (await _cenario.EventosAsync(piloto.Id, "TARSYSBOT")).Should().Be(eventosPiloto + 4, "remover o que não existe não avisa");
    }

    [Fact]
    public async Task Recusas_EscopoTipoFaixaPlanoDeOutroProduto_Inexistentes()
    {
        var bot = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        var crm = await _cenario.PlanoAsync("CRM", _soCoreCrm);
        var empresa = await _cenario.EmpresaAsync(bot);
        var chave = await _parametros.DefinicaoAsync();
        var semPlano = await _parametros.DefinicaoAsync(_semPlano);

        await CenarioParametros.DeveSerAsync(await _parametros.ValorNoPlanoAsync(semPlano, bot.Id, 120), HttpStatusCode.UnprocessableEntity, "REGRA_NEGOCIO");
        await CenarioParametros.DeveSerAsync(await _parametros.ValorNoPlanoAsync(chave, crm.Id, 120), HttpStatusCode.UnprocessableEntity, "REGRA_NEGOCIO");
        await CenarioParametros.DeveSerAsync(await _parametros.ValorNoPlanoAsync(chave, bot.Id, "cento e vinte"), HttpStatusCode.BadRequest, "VALIDACAO");
        await CenarioParametros.DeveSerAsync(await _parametros.ValorNaEmpresaAsync(chave, empresa.Id, true), HttpStatusCode.BadRequest, "VALIDACAO");
        await CenarioParametros.DeveSerAsync(await _parametros.ValorNoPlanoAsync(chave, bot.Id, 500), HttpStatusCode.UnprocessableEntity, "PARAMETRO_FORA_DA_FAIXA");
        await CenarioParametros.DeveSerAsync(await _parametros.ValorNaEmpresaAsync(chave, empresa.Id, 10), HttpStatusCode.UnprocessableEntity, "PARAMETRO_FORA_DA_FAIXA");

        (await _parametros.ValorNoPlanoAsync("bot.nao.existe", bot.Id, 120)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _parametros.ValorNoPlanoAsync(chave, Guid.CreateVersion7(), 120)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _parametros.ValorNaEmpresaAsync(chave, Guid.CreateVersion7(), 120)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _parametros.RemoverDoPlanoAsync(chave, Guid.CreateVersion7())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _parametros.RemoverDaEmpresaAsync("bot.nao.existe", empresa.Id)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _cenario.Staff.GetAsync($"/api/v1/empresas/{Guid.CreateVersion7()}/parametros?produto=TARSYSBOT", TestContext.Current.CancellationToken))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Auth_NaEmpresaPassaSemAvisar_NoPlano422_LidoPeloProdutoBackoffice()
    {
        var bot = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        var empresa = await _cenario.EmpresaAsync(bot);
        var eventos = await _cenario.EventosAsync(empresa.Id, "TARSYSBOT");

        await CenarioParametros.DeveSer204Async(await _parametros.ValorNaEmpresaAsync("auth.bloqueio.tentativas", empresa.Id, 7));
        (await _cenario.EventosAsync(empresa.Id, "TARSYSBOT")).Should().Be(eventos, "auth.* não vai para os produtos");
        await CenarioParametros.DeveSerAsync(await _parametros.ValorNoPlanoAsync("auth.bloqueio.tentativas", bot.Id, 7),
            HttpStatusCode.UnprocessableEntity, "REGRA_NEGOCIO");

        var resolvido = await _parametros.ResolvidoAsync(empresa.Id, "auth.bloqueio.tentativas", "BACKOFFICE");
        resolvido.GetProperty("valor").GetInt32().Should().Be(7);
        resolvido.GetProperty("origem").GetString().Should().Be("Empresa");
        (await _parametros.ResolvidoAsync(empresa.Id, "auth.bloqueio.minutos", "BACKOFFICE")).GetProperty("origem").GetString().Should().Be("Sistema");
    }
}

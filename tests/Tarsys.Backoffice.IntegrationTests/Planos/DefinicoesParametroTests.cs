using System.Net;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>
/// T025 (spec 007, US5; FR-013, FR-014, FR-017, FR-027, R7, R10): definições de parâmetro dos produtos pela API do staff, com
/// os eventos de cada mudança.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class DefinicoesParametroTests
{
    private static readonly string[] _soCoreBot = ["BOT.CORE"];
    private static readonly string[] _soCoreCrm = ["CRM.CORE"];
    private static readonly string[] _semSistema = ["Plano", "Empresa"];
    private static readonly string[] _comUnidade = ["Sistema", "Plano", "Empresa", "Unidade"];
    private static readonly string[] _soSistemaEEmpresa = ["Sistema", "Empresa"];
    private readonly BackofficeFactory _factory;
    private readonly CenarioPlanos _cenario;
    private readonly CenarioParametros _parametros;

    public DefinicoesParametroTests(BackofficeFactory factory)
    {
        _factory = factory;
        _cenario = new CenarioPlanos(factory);
        _parametros = new CenarioParametros(_cenario);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Criar_201_AvisaQuemTemBot_NaoQuemSoTemCrm_ConfiguracaoComEscoposDoContrato_Auditada()
    {
        var bot = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        var crm = await _cenario.PlanoAsync("CRM", _soCoreCrm);
        var comBot = await _cenario.EmpresaAsync(bot);
        var soCrm = await _cenario.EmpresaAsync(crm);
        var eventosBot = await _cenario.EventosAsync(comBot.Id, "TARSYSBOT");
        var eventosCrm = await _cenario.EventosAsync(soCrm.Id, "CRM");
        var chave = CenarioParametros.ChaveNova();

        var resposta = await _parametros.CriarAsync(chave);

        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        resposta.Headers.Location!.ToString().Should().Be($"/api/v1/parametros/{chave}");
        (await _cenario.EventosAsync(comBot.Id, "TARSYSBOT")).Should().Be(eventosBot + 1);
        (await _cenario.EventosAsync(soCrm.Id, "CRM")).Should().Be(eventosCrm);
        var naConfiguracao = await _parametros.NaConfiguracaoAsync(comBot.Id, chave);
        naConfiguracao.GetProperty("valor").GetInt32().Should().Be(100);
        naConfiguracao.GetProperty("escoposPermitidos").EnumerateArray().Select(e => e.GetString())
            .Should().Equal("Sistema", "Plano", "Tenant");

        var id = await _factory.ConsultarAsync<Guid>($"select \"Id\" from gestao.\"ParametroDefinicao\" where \"Chave\" = '{chave}'");
        (await _factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.ParametroDefinicao' and \"EntidadeId\" = '{id}'"))
            .Should().BeGreaterThan(0, "a definição é auditada (FR-027)");
    }

    [Fact]
    public async Task Criar_Recusas()
    {
        var chave = await _parametros.DefinicaoAsync();

        await CenarioParametros.DeveSerAsync(await _parametros.CriarAsync(chave), HttpStatusCode.Conflict, "CONFLITO");
        await CenarioParametros.DeveSerAsync(await _parametros.CriarAsync(CenarioParametros.ChaveNova("crm.envios")),
            HttpStatusCode.BadRequest, "VALIDACAO");
        await CenarioParametros.DeveSerAsync(await _parametros.CriarAsync(CenarioParametros.ChaveNova(), modulo: "BOT.NAO_EXISTE"),
            HttpStatusCode.BadRequest, "VALIDACAO");
        await CenarioParametros.DeveSerAsync(await _parametros.CriarAsync(CenarioParametros.ChaveNova(), escopos: _semSistema),
            HttpStatusCode.BadRequest, "VALIDACAO");
        await CenarioParametros.DeveSerAsync(await _parametros.CriarAsync(CenarioParametros.ChaveNova(), valorPadrao: "cem"),
            HttpStatusCode.BadRequest, "VALIDACAO");
        await CenarioParametros.DeveSerAsync(await _parametros.CriarAsync(CenarioParametros.ChaveNova(), tipo: "inteiro"),
            HttpStatusCode.BadRequest, "VALIDACAO");
        await CenarioParametros.DeveSerAsync(await _parametros.CriarAsync(CenarioParametros.ChaveNova(), valorPadrao: 300),
            HttpStatusCode.UnprocessableEntity, "PARAMETRO_FORA_DA_FAIXA");
        await CenarioParametros.DeveSerAsync(await _parametros.CriarAsync(CenarioParametros.ChaveNova("auth.envios"), modulo: "BACKOFFICE.AUTH"),
            HttpStatusCode.UnprocessableEntity, "REGRA_NEGOCIO");
    }

    [Fact]
    public async Task Editar_AvisaConformeOQueMudou()
    {
        var planoA = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        var planoB = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        var a = await _cenario.EmpresaAsync(planoA);
        var b = await _cenario.EmpresaAsync(planoB);
        var c = await _cenario.EmpresaAsync(planoA);
        var chave = await _parametros.DefinicaoAsync();
        await CenarioParametros.DeveSer204Async(await _parametros.ValorNoPlanoAsync(chave, planoB.Id, 120));
        await CenarioParametros.DeveSer204Async(await _parametros.ValorNaEmpresaAsync(chave, c.Id, 130));
        async Task<long[]> Eventos() =>
            [await _cenario.EventosAsync(a.Id, "TARSYSBOT"), await _cenario.EventosAsync(b.Id, "TARSYSBOT"), await _cenario.EventosAsync(c.Id, "TARSYSBOT")];
        var antes = await Eventos();

        await CenarioParametros.DeveSer204Async(await _parametros.EditarAsync(chave, 100, minimo: 10, maximo: 300, descricao: "Outra descrição."));
        (await Eventos()).Should().Equal(antes, "descrição e faixa não aparecem na configuração");

        await CenarioParametros.DeveSer204Async(await _parametros.EditarAsync(chave, 110, minimo: 10, maximo: 300));
        (await Eventos()).Should().Equal(antes[0] + 1, antes[1], antes[2]);
        (await _parametros.NaConfiguracaoAsync(a.Id, chave)).GetProperty("valor").GetInt32().Should().Be(110);

        await CenarioParametros.DeveSer204Async(await _parametros.EditarAsync(chave, 110, _comUnidade, minimo: 10, maximo: 300));
        (await Eventos()).Should().Equal(antes[0] + 2, antes[1] + 1, antes[2] + 1);
    }

    [Fact]
    public async Task Editar_Recusas()
    {
        var plano = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        var chave = await _parametros.DefinicaoAsync();
        await CenarioParametros.DeveSer204Async(await _parametros.ValorNoPlanoAsync(chave, plano.Id, 180));

        await CenarioParametros.DeveSerAsync(await _parametros.EditarAsync(chave, 100, tipo: "decimal"), HttpStatusCode.BadRequest, "VALIDACAO");
        await CenarioParametros.DeveSerAsync(await _parametros.EditarAsync(chave, 100, modulo: "BOT.FLUXOS"), HttpStatusCode.BadRequest, "VALIDACAO");
        var faixa = await _parametros.EditarAsync(chave, 100, maximo: 150);
        await CenarioParametros.DeveSerAsync(faixa, HttpStatusCode.Conflict, "CONFLITO");
        (await faixa.Content.ReadAsStringAsync(Ct)).Should().Contain(plano.Codigo);
        await CenarioParametros.DeveSerAsync(await _parametros.EditarAsync(chave, 100, _soSistemaEEmpresa), HttpStatusCode.Conflict, "CONFLITO");
        await CenarioParametros.DeveSerAsync(
            await _parametros.EditarAsync("auth.bloqueio.tentativas", 5, _soSistemaEEmpresa, 3, 10, tipo: "int", modulo: "BACKOFFICE.AUTH"),
            HttpStatusCode.UnprocessableEntity, "REGRA_NEGOCIO");
        (await _parametros.EditarAsync("bot.nao.existe", 100)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ListarEDetalhar_ComOsValoresGravados_Auditados()
    {
        var plano = await _cenario.PlanoAsync("TARSYSBOT", _soCoreBot);
        var empresa = await _cenario.EmpresaAsync(plano);
        var chave = await _parametros.DefinicaoAsync();
        await CenarioParametros.DeveSer204Async(await _parametros.ValorNoPlanoAsync(chave, plano.Id, 120));
        await CenarioParametros.DeveSer204Async(await _parametros.ValorNaEmpresaAsync(chave, empresa.Id, 150));

        using (var bot = await CenarioPlanos.JsonAsync(await _cenario.Staff.GetAsync("/api/v1/parametros?produto=TARSYSBOT&modulo=BOT.CAMPANHAS", Ct)))
        {
            var definicao = bot.RootElement.EnumerateArray().Single(d => d.GetProperty("chave").GetString() == chave);
            definicao.GetProperty("tipo").GetString().Should().Be("int");
            definicao.GetProperty("valorPadrao").GetInt32().Should().Be(100);
            definicao.GetProperty("somenteStaff").GetBoolean().Should().BeTrue();
        }

        using (var crm = await CenarioPlanos.JsonAsync(await _cenario.Staff.GetAsync("/api/v1/parametros?produto=CRM", Ct)))
        {
            crm.RootElement.EnumerateArray().Should().NotContain(d => d.GetProperty("chave").GetString() == chave);
        }

        using var detalhe = await CenarioPlanos.JsonAsync(await _cenario.Staff.GetAsync($"/api/v1/parametros/{chave}", Ct));
        var valores = detalhe.RootElement.GetProperty("valores").EnumerateArray()
            .ToDictionary(v => v.GetProperty("escopo").GetString()!, v => (Nome: v.GetProperty("nome").GetString(), Valor: v.GetProperty("valor").GetInt32()));
        valores["Plano"].Should().Be((plano.Codigo, 120));
        valores["Empresa"].Valor.Should().Be(150);
        (await _cenario.Staff.GetAsync("/api/v1/parametros/bot.nao.existe", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await _factory.ConsultarAsync<long>($"""
                select count(*) from comum."Auditoria" a join gestao."ParametroValor" v on a."EntidadeId" = v."Id"::text
                join gestao."ParametroDefinicao" d on d."Id" = v."DefinicaoId"
                where a."Entidade" = 'Gestao.ParametroValor' and d."Chave" = '{chave}'
                """))
            .Should().BeGreaterThanOrEqualTo(2, "os valores são auditados (FR-027)");
    }
}

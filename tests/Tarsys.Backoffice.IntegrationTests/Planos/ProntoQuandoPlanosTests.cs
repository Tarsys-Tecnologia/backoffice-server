using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>
/// T032 (spec 007, FR-028): o "Pronto quando" de ponta a ponta, como no quickstart. Plano <c>BOT_INICIAL</c>, licença do
/// piloto nele, exceção <c>BOT.CAMPANHAS</c>, parâmetro com 120 no plano; o receptor do Bot recebe
/// <c>ConfiguracaoTenantAlterada</c>; o <c>bot-api</c> lê módulos, limites e parâmetro; o terceiro acesso com o Bot é recusado
/// e a Minha empresa mostra <c>vagasTotal = 2</c>. Códigos e chave levam sufixo único (banco compartilhado entre testes).
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProntoQuandoPlanosTests
{
    private static readonly string[] _botInicial = ["BOT.CORE", "BOT.AUTOMACOES"];
    private static readonly string[] _soCoreCrm = ["CRM.CORE"];
    private static readonly string[] _bot = ["TARSYSBOT"];
    private static readonly string[] _crm = ["CRM"];
    private static readonly ValidadorSchema _configuracao = ValidadorSchema.DoContrato("configuracao.v1.schema.json");
    private readonly BackofficeFactory _factory;
    private readonly CenarioPlanos _cenario;
    private readonly CenarioParametros _parametros;

    public ProntoQuandoPlanosTests(BackofficeFactory factory)
    {
        _factory = factory;
        _cenario = new CenarioPlanos(factory);
        _parametros = new CenarioParametros(_cenario);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PlanoExcecaoEParametro_ChegamAoBot_ELimiteValeNaMinhaEmpresa()
    {
        // Piloto com CRM e Bot num plano legado qualquer.
        var legado = await _cenario.PlanoAsync("TARSYSBOT", ["BOT.CORE"]);
        var crm = await _cenario.PlanoAsync("CRM", _soCoreCrm);
        var piloto = await _cenario.EmpresaAsync(crm, legado);

        // 1. O staff cria BOT_INICIAL e põe a licença do Bot do piloto nele.
        var botInicial = await _cenario.PlanoAsync("TARSYSBOT", _botInicial,
            new Dictionary<string, int> { ["MaxUsuarios"] = 2, ["MaxInstancias"] = 1 }, CenarioPlanos.CodigoNovo("BOT_INICIAL"));
        var licenca = await _cenario.LicencaLidaAsync(piloto.Id, "TARSYSBOT");
        var edicao = await _cenario.Staff.PutAsJsonAsync($"/api/v1/licencas/{licenca.GetProperty("id").GetGuid()}",
            new { plano = botInicial.Codigo, validaAte = (DateTimeOffset?)null, versao = licenca.GetProperty("versao").GetString(), limites = (object?)null }, Ct);
        edicao.StatusCode.Should().Be(HttpStatusCode.NoContent, await edicao.Content.ReadAsStringAsync(Ct));

        // 2. Exceção BOT.CAMPANHAS e o parâmetro com 120 no plano.
        await CenarioParametros.DeveSer204Async(await _cenario.Staff.PutAsJsonAsync(
            $"/api/v1/empresas/{piloto.Id}/modulos/BOT.CAMPANHAS", new { ligado = true }, Ct));
        var chave = await _parametros.DefinicaoAsync();
        await CenarioParametros.DeveSer204Async(await _parametros.ValorNoPlanoAsync(chave, botInicial.Id, 120));

        // 3. O receptor do Bot recebe ConfiguracaoTenantAlterada do piloto.
        var aviso = await _factory.Receptor.EsperarAsync(r =>
        {
            var corpo = JsonNode.Parse(r.Corpo);
            return r.Url.Host == BackofficeFactory.HostBot
                && corpo?["eventType"]?.GetValue<string>() == "ConfiguracaoTenantAlterada"
                && corpo["tenantId"]?.GetValue<string>() == piloto.Id.ToString();
        }, Ct);
        aviso.AssinaturaValida(BackofficeFactory.SegredoBotTeste).Should().BeTrue();

        // 4. O bot-api lê o efetivo.
        using (var configuracao = await _cenario.ConfiguracaoAsync(piloto.Id, "TARSYSBOT"))
        {
            _configuracao.Validar(configuracao.RootElement.GetRawText()).Should().BeEmpty();
            var raiz = configuracao.RootElement;
            raiz.GetProperty("licenca").GetProperty("plano").GetString().Should().Be(botInicial.Codigo);
            raiz.GetProperty("modulos").EnumerateArray().Select(m => m.GetString()).Should().Equal("BOT.AUTOMACOES", "BOT.CAMPANHAS", "BOT.CORE");
            raiz.GetProperty("limites").EnumerateObject().Select(l => (l.Name, l.Value.GetInt32()))
                .Should().BeEquivalentTo([("MaxInstancias", 1), ("MaxUsuarios", 2)]);
            raiz.GetProperty("parametros").EnumerateArray().Single(p => p.GetProperty("chave").GetString() == chave)
                .GetProperty("valor").GetInt32().Should().Be(120);
        }

        // 5. Dois acessos com o Bot; o Administrador não libera o terceiro; a Minha empresa mostra o total.
        await _cenario.Identidades.AcessoAsync(piloto, produtos: _bot);
        await _cenario.Identidades.AcessoAsync(piloto, produtos: _bot);
        var admin = await _cenario.Identidades.AcessoAsync(piloto, Domain.Identidade.Acessos.Cargo.Administrador, produtos: _crm, unidades: []);
        var http = await _cenario.MinhaEmpresa.ClienteAsync(admin);
        var terceiro = await http.PostAsJsonAsync("/api/v1/acessos",
            new { nome = "Terceiro", usuario = $"t{Guid.NewGuid():N}"[..12], cargo = "Colaborador", unidades = new[] { piloto.Loja1 }, produtos = _bot }, Ct);
        terceiro.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, await terceiro.Content.ReadAsStringAsync(Ct));
        (await CenarioPlanos.CodigoErroAsync(terceiro)).Should().Be("LIMITE_LICENCA_ATINGIDO");

        using var empresa = JsonDocument.Parse(await http.GetStringAsync("/api/v1/empresa", Ct));
        var bot = empresa.RootElement.GetProperty("produtos").EnumerateArray().Single(p => p.GetProperty("produto").GetString() == "TARSYSBOT");
        bot.GetProperty("vagasTotal").GetInt32().Should().Be(2);
        bot.GetProperty("vagasUsadas").GetInt32().Should().Be(2);
    }
}

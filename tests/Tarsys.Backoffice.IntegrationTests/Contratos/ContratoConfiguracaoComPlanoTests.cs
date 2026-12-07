using System.Net.Http.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Planos;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// T030 (spec 007, FR-025, Art. VII): a configuração com plano, sobrescrita, exceção de módulo e parâmetros do plano e da
/// empresa passa no <c>configuracao.v1</c>; o <c>TenantProvisionado</c> v2 com os módulos do plano passa no schema dele. O
/// exemplo <c>configuracao.com-plano.json</c> é conferido no <see cref="ValidadorSchemaTests"/>.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ContratoConfiguracaoComPlanoTests
{
    private static readonly ValidadorSchema _configuracao = ValidadorSchema.DoContrato("configuracao.v1.schema.json");
    private static readonly ValidadorSchema _provisionado = ValidadorSchema.DoContrato("eventos/TenantProvisionado.v2.schema.json");
    private static readonly string[] _botInicial = ["BOT.CORE", "BOT.AUTOMACOES"];
    private readonly BackofficeFactory _factory;
    private readonly CenarioPlanos _cenario;
    private readonly CenarioParametros _parametros;

    public ContratoConfiguracaoComPlanoTests(BackofficeFactory factory)
    {
        _factory = factory;
        _cenario = new CenarioPlanos(factory);
        _parametros = new CenarioParametros(_cenario);
    }

    [Fact]
    public async Task ConfiguracaoComTudoDaFeature_PassaNoSchema_EProvisionamentoTambem()
    {
        var plano = await _cenario.PlanoAsync("TARSYSBOT", _botInicial, new Dictionary<string, int> { ["MaxUsuarios"] = 2, ["MaxInstancias"] = 1 });
        var empresa = await _cenario.Identidades.EmpresaAsync();
        await _cenario.LicencaAsync(empresa.Id, plano, new Dictionary<string, int> { ["MaxMensagensMes"] = 3000 });
        await CenarioParametros.DeveSer204Async(await _cenario.Staff.PutAsJsonAsync(
            $"/api/v1/empresas/{empresa.Id}/modulos/BOT.CAMPANHAS", new { ligado = true }, TestContext.Current.CancellationToken));
        var doPlano = await _parametros.DefinicaoAsync();
        var daEmpresa = await _parametros.DefinicaoAsync();
        await CenarioParametros.DeveSer204Async(await _parametros.ValorNoPlanoAsync(doPlano, plano.Id, 120));
        await CenarioParametros.DeveSer204Async(await _parametros.ValorNaEmpresaAsync(daEmpresa, empresa.Id, 150));

        using var configuracao = await _cenario.ConfiguracaoAsync(empresa.Id, "TARSYSBOT");

        _configuracao.Validar(configuracao.RootElement.GetRawText()).Should().BeEmpty();
        var raiz = configuracao.RootElement;
        raiz.GetProperty("modulos").EnumerateArray().Select(m => m.GetString()).Should().Equal("BOT.AUTOMACOES", "BOT.CAMPANHAS", "BOT.CORE");
        raiz.GetProperty("limites").EnumerateObject().Select(l => (l.Name, l.Value.GetInt32()))
            .Should().BeEquivalentTo([("MaxInstancias", 1), ("MaxMensagensMes", 3000), ("MaxUsuarios", 2)]);
        var parametros = raiz.GetProperty("parametros").EnumerateArray().ToDictionary(p => p.GetProperty("chave").GetString()!, p => p.GetProperty("valor").GetInt32());
        parametros[doPlano].Should().Be(120);
        parametros[daEmpresa].Should().Be(150);

        var corpo = await _factory.ConsultarAsync<string>(
            $"select \"Conteudo\" from comum.\"OutboxMensagem\" where \"EventType\" = 'TenantProvisionado' and \"EmpresaId\" = '{empresa.Id}'");
        _provisionado.Validar(corpo).Should().BeEmpty();
        JsonNode.Parse(corpo)!["modulos"]!.AsArray().Select(m => m!.GetValue<string>()).Should().Equal("BOT.AUTOMACOES", "BOT.CORE");
    }
}

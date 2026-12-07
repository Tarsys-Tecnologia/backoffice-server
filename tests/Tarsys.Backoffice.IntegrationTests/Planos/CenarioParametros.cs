using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>Apoio dos testes de parâmetros da 007 (T025, T026, T032): definições e valores pela API do staff.</summary>
public sealed class CenarioParametros(CenarioPlanos cenario)
{
    public static readonly string[] TodosOsEscopos = ["Sistema", "Plano", "Empresa"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Staff => cenario.Staff;

    /// <summary>Chave única por teste (as definições são globais no banco compartilhado).</summary>
    public static string ChaveNova(string prefixo = "bot.envios") => $"{prefixo}.b{Guid.NewGuid():N}";

    public Task<HttpResponseMessage> CriarAsync(string chave, string modulo = "BOT.CAMPANHAS", string tipo = "int", object? valorPadrao = null,
        string[]? escopos = null, decimal? minimo = 50, decimal? maximo = 200, string[]? valoresPermitidos = null) =>
        Staff.PostAsJsonAsync("/api/v1/parametros", new
        {
            chave,
            tipo,
            modulo,
            valorPadrao = valorPadrao ?? 100,
            escoposPermitidos = escopos ?? TodosOsEscopos,
            descricao = "Percentual de bloqueio dos envios.",
            minimo,
            maximo,
            valoresPermitidos,
        }, Ct);

    /// <summary>Cria <c>int</c> 100 (50–200) em <c>BOT.CAMPANHAS</c>, ou com os escopos dados; 201 esperado.</summary>
    public async Task<string> DefinicaoAsync(string[]? escopos = null)
    {
        var chave = ChaveNova();
        var resposta = await CriarAsync(chave, escopos: escopos);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        return chave;
    }

    public Task<HttpResponseMessage> EditarAsync(string chave, object valorPadrao, string[]? escopos = null, decimal? minimo = 50,
        decimal? maximo = 200, string descricao = "Percentual de bloqueio dos envios.", string tipo = "int", string modulo = "BOT.CAMPANHAS") =>
        Staff.PutAsJsonAsync($"/api/v1/parametros/{chave}", new
        {
            tipo,
            modulo,
            valorPadrao,
            escoposPermitidos = escopos ?? TodosOsEscopos,
            descricao,
            minimo,
            maximo,
            valoresPermitidos = (string[]?)null,
        }, Ct);

    public Task<HttpResponseMessage> ValorNoPlanoAsync(string chave, Guid planoId, object valor) =>
        Staff.PutAsJsonAsync($"/api/v1/parametros/{chave}/valores/planos/{planoId}", new { valor }, Ct);

    public Task<HttpResponseMessage> ValorNaEmpresaAsync(string chave, Guid empresaId, object valor) =>
        Staff.PutAsJsonAsync($"/api/v1/parametros/{chave}/valores/empresas/{empresaId}", new { valor }, Ct);

    public Task<HttpResponseMessage> RemoverDoPlanoAsync(string chave, Guid planoId) =>
        Staff.DeleteAsync($"/api/v1/parametros/{chave}/valores/planos/{planoId}", Ct);

    public Task<HttpResponseMessage> RemoverDaEmpresaAsync(string chave, Guid empresaId) =>
        Staff.DeleteAsync($"/api/v1/parametros/{chave}/valores/empresas/{empresaId}", Ct);

    public static async Task DeveSer204Async(HttpResponseMessage resposta) =>
        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, await resposta.Content.ReadAsStringAsync(Ct));

    public static async Task DeveSerAsync(HttpResponseMessage resposta, HttpStatusCode status, string codigo)
    {
        resposta.StatusCode.Should().Be(status, await resposta.Content.ReadAsStringAsync(Ct));
        (await CenarioPlanos.CodigoErroAsync(resposta)).Should().Be(codigo);
    }

    /// <summary>O parâmetro na configuração do produto lida com o token de serviço.</summary>
    public async Task<JsonElement> NaConfiguracaoAsync(Guid empresaId, string chave, string produto = "TARSYSBOT")
    {
        using var configuracao = await cenario.ConfiguracaoAsync(empresaId, produto);
        return configuracao.RootElement.GetProperty("parametros").EnumerateArray()
            .Single(p => p.GetProperty("chave").GetString() == chave).Clone();
    }

    /// <summary><c>GET /empresas/{id}/parametros?produto=</c>: o resolvido da chave, com a origem.</summary>
    public async Task<JsonElement> ResolvidoAsync(Guid empresaId, string chave, string produto = "TARSYSBOT")
    {
        var resposta = await Staff.GetAsync($"/api/v1/empresas/{empresaId}/parametros?produto={produto}", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await CenarioPlanos.JsonAsync(resposta);
        return json.RootElement.EnumerateArray().Single(p => p.GetProperty("chave").GetString() == chave).Clone();
    }
}

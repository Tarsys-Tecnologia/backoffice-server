using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// Cadastra o produto <c>AGRO</c> e o módulo <c>AGRO.CORE</c> pela API do staff. Aceita 409 porque dois testes usam o
/// código literal no mesmo banco e a ordem das classes não é garantida.
/// </summary>
internal static class ProdutoAgro
{
    public static async Task GarantirAsync(HttpClient staff)
    {
        var ct = TestContext.Current.CancellationToken;
        var produto = await staff.PostAsJsonAsync("/api/v1/produtos", new { codigo = "AGRO", nome = "Tarsys Agro", prefixoModulo = "AGRO." }, ct);
        produto.StatusCode.Should().BeOneOf([HttpStatusCode.Created, HttpStatusCode.Conflict], await produto.Content.ReadAsStringAsync(ct));
        var modulo = await staff.PostAsJsonAsync("/api/v1/produtos/AGRO/modulos", new { codigo = "AGRO.CORE", nome = "Núcleo", ordem = 1 }, ct);
        modulo.StatusCode.Should().BeOneOf([HttpStatusCode.Created, HttpStatusCode.Conflict], await modulo.Content.ReadAsStringAsync(ct));
    }
}

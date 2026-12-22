using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.IdentityModel.JsonWebTokens;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Planos;
using Tarsys.Backoffice.IntegrationTests.Suporte;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// "Pronto quando" do catálogo dinâmico: um produto novo (AGRO, só configuração e cadastro) funciona de ponta a ponta sem
/// mudar código. Este é o único teste que usa o código literal <c>AGRO</c>; os demais geram códigos aleatórios.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProntoQuandoCatalogoTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProdutoAgro_SemMudarCodigo_FuncionaDePontaAPonta()
    {
        var planos = new CenarioPlanos(factory);

        // 1. O staff cadastra produto, módulo, plano e preço.
        (await planos.Staff.PostAsJsonAsync("/api/v1/produtos", new { codigo = "AGRO", nome = "Tarsys Agro", prefixoModulo = "AGRO." }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await planos.Staff.PostAsJsonAsync("/api/v1/produtos/AGRO/modulos", new { codigo = "AGRO.CORE", nome = "Núcleo", ordem = 1 }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        var plano = await planos.PlanoAsync("AGRO", ["AGRO.CORE"], codigo: CenarioPlanos.CodigoNovo("AGRO"));
        (await planos.Staff.PutAsJsonAsync($"/api/v1/planos/{plano.Id}/preco",
            new { precoMensal = 9900, versao = await planos.VersaoPlanoAsync(plano.Id) }, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 2. Empresa com licença do AGRO e um acesso com o produto.
        var empresa = await planos.EmpresaAsync(plano);
        var acesso = await planos.Identidades.AcessoAsync(empresa, produtos: ["AGRO"]);

        // 3. Login em agro-web: aud == AGRO, e o refresh funciona.
        var navegador = new ClienteOidc(factory);
        using var tokens = await navegador.LoginAsync("agro-web", acesso);
        var validacao = await navegador.ValidarComJwksAsync(tokens.RootElement.GetProperty("access_token").GetString()!, "AGRO");
        validacao.IsValid.Should().BeTrue(validacao.Exception?.Message);
        ((JsonWebToken)validacao.SecurityToken).GetClaim("tenant_id").Value.Should().Be(empresa.Id.ToString());
        var renovado = await navegador.RenovarAsync("agro-web", tokens.RootElement.GetProperty("refresh_token").GetString()!);
        renovado.StatusCode.Should().Be(HttpStatusCode.OK, await renovado.Content.ReadAsStringAsync(Ct));

        // 4. O staff abre sessão de suporte no AGRO.
        var staff = await new CenarioSuporte(factory).StaffAsync();
        var suporte = await CenarioSuporte.AbrirAsync(staff.Api, empresa.Id, "AGRO");
        suporte.StatusCode.Should().Be(HttpStatusCode.Created, await suporte.Content.ReadAsStringAsync(Ct));

        // 5. O agro-api lê a configuração da empresa com os módulos do plano.
        var token = await ConfiguracaoApoio.TokenServicoAsync(factory, "agro-api");
        var configuracao = await ConfiguracaoApoio.LerAsync(factory, token, empresa.Id, "AGRO");
        configuracao.StatusCode.Should().Be(HttpStatusCode.OK, await configuracao.Content.ReadAsStringAsync(Ct));
        using var json = await ConfiguracaoApoio.JsonAsync(configuracao);
        json.RootElement.GetProperty("produto").GetString().Should().Be("AGRO");
        json.RootElement.GetProperty("modulos").EnumerateArray().Select(m => m.GetString() ?? m.GetProperty("codigo").GetString())
            .Should().Contain("AGRO.CORE");
    }
}

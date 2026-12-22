using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Tarsys.Backoffice.Api.Seguranca.Oidc;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>Task 7 (catálogo dinâmico): o produto de cada cliente OIDC vem da configuração.</summary>
public sealed class ClientesProdutoTests
{
    private static ClientesProdutoConfigurados Criar() => new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Oidc:Clientes:agro-web:Tipo"] = "publico",
        ["Oidc:Clientes:agro-web:Produto"] = "AGRO",
        ["Oidc:Clientes:agro-api:Tipo"] = "confidencial",
        ["Oidc:Clientes:agro-api:Produto"] = "AGRO",
        ["Oidc:Clientes:backoffice-web:Tipo"] = "publico",
        ["Oidc:Clientes:sem-produto:Tipo"] = "publico",
        ["Oidc:Clientes:sem-produto-api:Tipo"] = "confidencial",
    }).Build());

    [Fact]
    public void ProdutoDoFront_PublicoComProduto() => Criar().ProdutoDoFront("agro-web").Should().Be("AGRO");

    [Fact]
    public void ProdutoDoFront_Confidencial_Nulo() => Criar().ProdutoDoFront("agro-api").Should().BeNull();

    [Fact]
    public void ProdutoDoServico_ConfidencialComProduto()
    {
        Criar().ProdutoDoServico("agro-api").Should().Be("AGRO");
        Criar().ProdutoDoServico("agro-web").Should().BeNull();
    }

    [Theory]
    [InlineData("backoffice-web")]
    [InlineData("sem-produto")]
    [InlineData("sem-produto-api")]
    [InlineData("inexistente")]
    public void SemProduto_Nulo(string cliente)
    {
        Criar().ProdutoDoFront(cliente).Should().BeNull();
        Criar().ProdutoDoServico(cliente).Should().BeNull();
    }
}

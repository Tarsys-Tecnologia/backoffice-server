using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>Catálogo dinâmico de produtos: fábrica e renomeação do <see cref="ProdutoTarsys"/>.</summary>
public sealed class ProdutoTarsysTests
{
    [Fact]
    public void Criar_Valido_LicenciavelComPrefixo()
    {
        var resultado = ProdutoTarsys.Criar("AGRO", "Tarsys Agro", "AGRO.");

        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Codigo.Should().Be("AGRO");
        resultado.Value.Nome.Should().Be("Tarsys Agro");
        resultado.Value.Licenciavel.Should().BeTrue();
        resultado.Value.PrefixoModulo.Should().Be("AGRO.");
    }

    [Theory]
    [InlineData("agro", "Tarsys Agro", "AGRO.", "codigo")]
    [InlineData("A", "Tarsys Agro", "A.", "codigo")]
    [InlineData("1AGRO", "Tarsys Agro", "AGRO.", "codigo")]
    [InlineData("AGRO-X", "Tarsys Agro", "AGRO.", "codigo")]
    [InlineData("AGRO", "Tarsys Agro", "AGRO", "prefixoModulo")]
    [InlineData("AGRO", "Tarsys Agro", "agro.", "prefixoModulo")]
    [InlineData("AGRO\n", "Tarsys Agro", "AGRO.", "codigo")]
    [InlineData("AGRO", "Tarsys Agro", "AGRO.\n", "prefixoModulo")]
    [InlineData("AGRO", "", "AGRO.", "nome")]
    public void Criar_FormatoInvalido_Recusa(string codigo, string nome, string prefixo, string campo)
    {
        var resultado = ProdutoTarsys.Criar(codigo, nome, prefixo);

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
        resultado.Error.Campos.Should().ContainKey(campo);
    }

    [Fact]
    public void Criar_NomeCom101Caracteres_Recusa()
    {
        var resultado = ProdutoTarsys.Criar("AGRO", new string('a', 101), "AGRO.");

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
        resultado.Error.Campos.Should().ContainKey("nome");
    }

    [Fact]
    public void Renomear_TiraEspacos()
    {
        var produto = ProdutoTarsys.Criar("AGRO", "Tarsys Agro", "AGRO.").Value;

        var resultado = produto.Renomear("  Agro  ");

        resultado.IsSuccess.Should().BeTrue();
        produto.Nome.Should().Be("Agro");
    }

    [Fact]
    public void Renomear_Vazio_Recusa()
    {
        var produto = ProdutoTarsys.Criar("AGRO", "Tarsys Agro", "AGRO.").Value;

        produto.Renomear("  ").Error!.Campos.Should().ContainKey("nome");
        produto.Nome.Should().Be("Tarsys Agro");
    }
}

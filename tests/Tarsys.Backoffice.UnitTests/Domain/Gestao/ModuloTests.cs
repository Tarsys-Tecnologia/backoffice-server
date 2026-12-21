using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>Catálogo dinâmico de produtos: fábrica e edição do <see cref="Modulo"/>.</summary>
public sealed class ModuloTests
{
    private static readonly ProdutoTarsys _agro = ProdutoTarsys.Criar("AGRO", "Tarsys Agro", "AGRO.").Value;

    [Fact]
    public void ModuloCriar_ComPrefixoDoProduto()
    {
        var resultado = Modulo.Criar(_agro, "AGRO.CORE", "Núcleo", 1);

        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Produto.Should().Be("AGRO");
        resultado.Value.Codigo.Should().Be("AGRO.CORE");
        resultado.Value.Ordem.Should().Be(1);
    }

    [Theory]
    [InlineData("CRM.X")]
    [InlineData("AGRO.")]
    [InlineData("agro.core")]
    [InlineData("AGRO.CORE\n")]
    public void ModuloCriar_CodigoForaDoPrefixo_Recusa(string codigo)
    {
        var resultado = Modulo.Criar(_agro, codigo, "Núcleo", 1);

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
        resultado.Error.Campos.Should().ContainKey("codigo");
    }

    [Fact]
    public void ModuloCriar_ProdutoNaoLicenciavel_Recusa()
    {
        var backoffice = new ProdutoTarsys(ProdutoTarsys.Backoffice, "Backoffice", licenciavel: false, "BACKOFFICE.");

        var resultado = Modulo.Criar(backoffice, "BACKOFFICE.X", "X", 1);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
    }

    [Fact]
    public void ModuloEditar_Valido_AtualizaNomeEOrdem()
    {
        var modulo = Modulo.Criar(_agro, "AGRO.CORE", "Núcleo", 1).Value;

        modulo.Editar("  Base  ", 3).IsSuccess.Should().BeTrue();

        modulo.Nome.Should().Be("Base");
        modulo.Ordem.Should().Be(3);
    }

    [Fact]
    public void ModuloEditar_OrdemMenorQueUm_Recusa()
    {
        var modulo = Modulo.Criar(_agro, "AGRO.CORE", "Núcleo", 1).Value;

        var resultado = modulo.Editar("Núcleo", 0);

        resultado.Error!.Campos.Should().ContainKey("ordem");
        modulo.Ordem.Should().Be(1);
    }
}

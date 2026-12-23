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

    private static ProdutoTarsys NovoProduto() => ProdutoTarsys.Criar("AGRO", "Tarsys Agro", "AGRO.").Value;

    [Fact]
    public void ProdutoNovo_NasceSemPerfil() =>
        NovoProduto().Sessao.Should().Be(PerfilSessao.Vazio);

    [Fact]
    public void DefinirSessao_DentroDoTeto_GravaOPerfil()
    {
        var produto = NovoProduto();
        var perfil = new PerfilSessao(15, 10080, 720, 10080, 720);

        produto.DefinirSessao(perfil).IsSuccess.Should().BeTrue();

        produto.Sessao.Should().Be(perfil);
    }

    [Fact]
    public void DefinirSessao_Vazio_VoltaAHerdar()
    {
        var produto = NovoProduto();
        produto.DefinirSessao(new PerfilSessao(10, 30, 8, 20, 4));

        produto.DefinirSessao(PerfilSessao.Vazio).IsSuccess.Should().BeTrue();

        produto.Sessao.Should().Be(PerfilSessao.Vazio);
    }

    [Theory]
    [InlineData(4, 30, 8, 30, 8, "tokenAcessoMinutos")]
    [InlineData(16, 30, 8, 30, 8, "tokenAcessoMinutos")]
    [InlineData(10, 4, 8, 30, 8, "colaboradorOciosoMinutos")]
    [InlineData(10, 10081, 8, 30, 8, "colaboradorOciosoMinutos")]
    [InlineData(10, 30, 0, 30, 8, "colaboradorMaximoHoras")]
    [InlineData(10, 30, 721, 30, 8, "colaboradorMaximoHoras")]
    [InlineData(10, 30, 8, 4, 8, "privilegiadaOciosoMinutos")]
    [InlineData(10, 30, 8, 10081, 8, "privilegiadaOciosoMinutos")]
    [InlineData(10, 30, 8, 30, 0, "privilegiadaMaximoHoras")]
    [InlineData(10, 30, 8, 30, 721, "privilegiadaMaximoHoras")]
    [InlineData(0, 30, 8, 30, 8, "tokenAcessoMinutos")]
    [InlineData(10, -1, 8, 30, 8, "colaboradorOciosoMinutos")]
    public void DefinirSessao_ForaDoTeto_RecusaCampoACampo(
        int token, int ocioso, int maximo, int privOcioso, int privMaximo, string campo)
    {
        var produto = NovoProduto();

        var resultado = produto.DefinirSessao(new PerfilSessao(token, ocioso, maximo, privOcioso, privMaximo));

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
        resultado.Error.Campos.Should().ContainKey(campo);
        produto.Sessao.Should().Be(PerfilSessao.Vazio);
    }

    [Fact]
    public void DefinirSessao_ProdutoNaoLicenciavel_RegraNegocio()
    {
        var backoffice = new ProdutoTarsys("BACKOFFICE", "Backoffice", false, "BACKOFFICE.");

        var resultado = backoffice.DefinirSessao(new PerfilSessao(10, 30, 8, 30, 8));

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
    }

    [Fact]
    public void Renomear_Vazio_Recusa()
    {
        var produto = ProdutoTarsys.Criar("AGRO", "Tarsys Agro", "AGRO.").Value;

        produto.Renomear("  ").Error!.Campos.Should().ContainKey("nome");
        produto.Nome.Should().Be("Tarsys Agro");
    }
}

using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Parametros;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>T003 (spec 007; data-model "Regras puras"; research R2, R5, R7, R8): limites, módulos, parâmetros e vagas efetivos.</summary>
public sealed class ResolucaoTests
{
    [Fact]
    public void Limites_SobrescritaVence_PlanoDepois_AusenteFicaSemChave()
    {
        var plano = new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 2, [CatalogoLimites.MaxInstancias] = 1 };
        var sobrescrita = new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 5, [CatalogoLimites.MaxUnidades] = 3 };

        var efetivos = CatalogoLimites.Efetivos(plano, sobrescrita);

        efetivos.Should().BeEquivalentTo(new Dictionary<string, int>
        {
            [CatalogoLimites.MaxInstancias] = 1,
            [CatalogoLimites.MaxUnidades] = 3,
            [CatalogoLimites.MaxUsuarios] = 5,
        });
        efetivos.Keys.Should().Equal(["MaxInstancias", "MaxUnidades", "MaxUsuarios"], "ordem ordinal estável para o ETag");
        efetivos.Should().NotContainKey(CatalogoLimites.MaxMensagensMes);
    }

    [Fact]
    public void Limites_SemNada_Vazio() =>
        CatalogoLimites.Efetivos(new Dictionary<string, int>(), new Dictionary<string, int>()).Should().BeEmpty();

    [Fact]
    public void Limites_ChaveForaDoCatalogoOuNegativo_ValidacaoNoCampo()
    {
        var fora = CatalogoLimites.Validar(new Dictionary<string, int> { ["MaxContatos"] = 10 }, "limites");
        var negativo = CatalogoLimites.Validar(new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = -1 }, "limites");

        fora!.Code.Should().Be(Error.Codigos.Validacao);
        fora.Campos.Should().ContainKey("limites.MaxContatos");
        negativo!.Code.Should().Be(Error.Codigos.Validacao);
        negativo.Campos.Should().ContainKey("limites.MaxUsuarios");
        CatalogoLimites.Validar(new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 0 }, "limites").Should().BeNull("zero é aceito");
    }

    [Fact]
    public void Modulos_PlanoMaisLigadosMenosDesligados_OrdemOrdinal()
    {
        var efetivos = ModulosEfetivos.Calcular(
            ["BOT.CORE", "BOT.AUTOMACOES", "BOT.FLUXOS"],
            [("BOT.CAMPANHAS", true), ("BOT.FLUXOS", false), ("BOT.CORE", true)]);

        efetivos.Should().Equal("BOT.AUTOMACOES", "BOT.CAMPANHAS", "BOT.CORE");
    }

    [Theory]
    [InlineData("150", "120", "150", OrigemParametro.Empresa)]
    [InlineData(null, "120", "120", OrigemParametro.Plano)]
    [InlineData(null, null, "100", OrigemParametro.Sistema)]
    public void Parametro_EmpresaPlanoSistema(string? empresa, string? plano, string esperado, OrigemParametro origem)
    {
        var resolvido = ResolucaoParametro.Resolver(empresa, plano, "100");

        resolvido.Valor.Should().Be(esperado);
        resolvido.Origem.Should().Be(origem);
    }

    [Theory]
    [InlineData(0, null, true)]
    [InlineData(1, 2, true)]
    [InlineData(2, 2, false)]
    [InlineData(4, 2, false)]
    [InlineData(0, 0, false)]
    public void Vagas_Cabe(int usadas, int? limite, bool cabe) => Vagas.Cabe(usadas, limite).Should().Be(cabe);
}

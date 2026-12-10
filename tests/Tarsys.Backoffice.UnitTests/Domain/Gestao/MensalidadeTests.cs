using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>T003 (spec 008, research R2, FR-003): mensalidade como função pura.</summary>
public sealed class MensalidadeTests
{
    private static readonly Dictionary<string, int> _semSobrescrita = [];

    /// <summary>Plano BOT_INICIAL (2 usuários) com preço 149,90 e MaxInstancias 1.</summary>
    private static Plano PlanoComPreco(long? preco = 14990)
    {
        var plano = Plano.Criar(PlanoTests.Bot, "BOT_INICIAL", "Bot inicial", null, ["BOT.CORE", "BOT.AUTOMACOES"], PlanoTests.ModulosBot,
            new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 2, [CatalogoLimites.MaxInstancias] = 1 }, PlanoTests.Agora).Value;
        plano.DefinirPreco(preco, PlanoTests.Agora);
        return plano;
    }

    private static readonly ItemPrecoExtra[] _precos =
    [
        new(TipoExtra.Limite, CatalogoLimites.MaxInstancias, 5990),
        new(TipoExtra.Modulo, "BOT.ATENDIMENTO", 3990),
    ];

    [Fact]
    public void Calcular_ExemploDaSpec_PlanoMaisExtraMaisModulo()
    {
        var resultado = Mensalidade.Calcular(PlanoComPreco(), new Dictionary<string, int> { [CatalogoLimites.MaxInstancias] = 2 },
            ["BOT.ATENDIMENTO"], _precos);

        resultado.Itens.Select(i => (i.Tipo, i.Descricao, i.Quantidade, i.PrecoUnitario, i.Total)).Should().Equal(
            (TipoItemFatura.Plano, "Plano BOT_INICIAL", 1, 14990L, 14990L),
            (TipoItemFatura.Extra, "Limite extra MaxInstancias", 1, 5990L, 5990L),
            (TipoItemFatura.Extra, "Módulo BOT.ATENDIMENTO", 1, 3990L, 3990L));
        resultado.Total.Should().Be(24970);
        resultado.Avisos.Should().BeEmpty();
        resultado.Cobravel.Should().BeTrue();
    }

    [Fact]
    public void Calcular_ExcedenteMultiplicaPeloPreco()
    {
        var resultado = Mensalidade.Calcular(PlanoComPreco(), new Dictionary<string, int> { [CatalogoLimites.MaxInstancias] = 4 }, [], _precos);

        resultado.Itens[1].Quantidade.Should().Be(3);
        resultado.Itens[1].Total.Should().Be(3 * 5990);
    }

    [Fact]
    public void Calcular_PlanoSemPreco_AvisaENaoECobravel()
    {
        var resultado = Mensalidade.Calcular(PlanoComPreco(preco: null), _semSobrescrita, [], _precos);

        resultado.Itens.Should().BeEmpty();
        resultado.Avisos.Should().ContainSingle(a => a.Codigo == Mensalidade.PlanoSemPreco && a.Item == "BOT_INICIAL");
        resultado.Cobravel.Should().BeFalse();
    }

    [Fact]
    public void Calcular_PlanoGratisSemExtras_TotalZeroNaoECobravel()
    {
        var resultado = Mensalidade.Calcular(PlanoComPreco(preco: 0), _semSobrescrita, [], _precos);

        resultado.Total.Should().Be(0);
        resultado.Cobravel.Should().BeFalse();
    }

    [Fact]
    public void Calcular_SobrescritaAbaixoDoPlano_SemDesconto()
    {
        var resultado = Mensalidade.Calcular(PlanoComPreco(), new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 1 }, [], _precos);

        resultado.Itens.Should().ContainSingle();
        resultado.Total.Should().Be(14990);
    }

    [Fact]
    public void Calcular_ExcedenteSemPreco_AvisaSemItem()
    {
        var resultado = Mensalidade.Calcular(PlanoComPreco(), new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 5 }, [], _precos);

        resultado.Itens.Should().ContainSingle();
        resultado.Avisos.Should().ContainSingle(a => a.Codigo == Mensalidade.ExtraSemPreco && a.Item == CatalogoLimites.MaxUsuarios);
    }

    [Fact]
    public void Calcular_PlanoSemLimiteNaChave_SobrescritaNaoGeraExtra()
    {
        // Chave ausente no plano = sem limite (007): qualquer sobrescrita fica abaixo; não há o que cobrar (Q3).
        var resultado = Mensalidade.Calcular(PlanoComPreco(), new Dictionary<string, int> { [CatalogoLimites.MaxUnidades] = 10 }, [],
            [.. _precos, new ItemPrecoExtra(TipoExtra.Limite, CatalogoLimites.MaxUnidades, 1000)]);

        resultado.Itens.Should().ContainSingle();
        resultado.Avisos.Should().BeEmpty();
    }

    [Fact]
    public void Calcular_ModuloPorExcecaoSemPreco_Avisa()
    {
        var resultado = Mensalidade.Calcular(PlanoComPreco(), _semSobrescrita, ["BOT.CAMPANHAS"], _precos);

        resultado.Itens.Should().ContainSingle();
        resultado.Avisos.Should().ContainSingle(a => a.Codigo == Mensalidade.ExtraSemPreco && a.Item == "BOT.CAMPANHAS");
    }

    [Fact]
    public void Calcular_ModuloLigadoQueJaEstaNoPlano_NaoCobra()
    {
        var resultado = Mensalidade.Calcular(PlanoComPreco(), _semSobrescrita, ["BOT.AUTOMACOES"],
            [.. _precos, new ItemPrecoExtra(TipoExtra.Modulo, "BOT.AUTOMACOES", 999)]);

        resultado.Itens.Should().ContainSingle();
    }

    [Fact]
    public void Calcular_OrdemEstavel_PlanoLimitesEModulosEmOrdemOrdinal()
    {
        var resultado = Mensalidade.Calcular(PlanoComPreco(),
            new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 3, [CatalogoLimites.MaxInstancias] = 2 },
            ["BOT.FLUXOS", "BOT.ATENDIMENTO"],
            [.. _precos, new ItemPrecoExtra(TipoExtra.Limite, CatalogoLimites.MaxUsuarios, 1000), new ItemPrecoExtra(TipoExtra.Modulo, "BOT.FLUXOS", 2000)]);

        resultado.Itens.Select(i => i.Descricao).Should().Equal(
            "Plano BOT_INICIAL", "Limite extra MaxInstancias", "Limite extra MaxUsuarios", "Módulo BOT.ATENDIMENTO", "Módulo BOT.FLUXOS");
    }
}

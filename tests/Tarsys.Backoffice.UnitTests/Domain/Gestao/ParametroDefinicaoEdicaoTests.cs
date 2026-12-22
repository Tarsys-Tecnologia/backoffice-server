using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Parametros;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>T006 (spec 007, research R7, FR-013, FR-017): definições dos produtos, edição e valores no plano.</summary>
public sealed class ParametroDefinicaoEdicaoTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly EscopoParametro[] _todos = [EscopoParametro.Sistema, EscopoParametro.Plano, EscopoParametro.Empresa];

    private static Result<ParametroDefinicao> Criar(string chave = "bot.envios.bloqueioPercentual", string modulo = "BOT.CAMPANHAS",
        string padrao = "100", EscopoParametro[]? escopos = null, decimal? minimo = 50, decimal? maximo = 200) =>
        ParametroDefinicao.CriarDeProduto(chave, TipoParametro.Int, padrao, modulo, PrefixoDoProduto(modulo), escopos ?? _todos,
            "Bloqueio de envios", minimo, maximo, null);

    /// <summary>O que o catálogo devolve para o módulo: o prefixo do produto, ou nulo para o Backoffice.</summary>
    private static string? PrefixoDoProduto(string modulo) =>
        modulo.StartsWith("BACKOFFICE.", StringComparison.Ordinal) ? null : modulo[..(modulo.IndexOf('.', StringComparison.Ordinal) + 1)];

    [Fact]
    public void CriarDeProduto_GravaOsDados_SomenteStaff()
    {
        var definicao = Criar().Value;

        definicao.Chave.Should().Be("bot.envios.bloqueioPercentual");
        definicao.Modulo.Should().Be("BOT.CAMPANHAS");
        definicao.ValorPadrao.Should().Be("100");
        definicao.EscoposPermitidos.Should().Equal(_todos);
        definicao.SomenteStaff.Should().BeTrue();
    }

    [Theory]
    [InlineData("crm.envios.x", "BOT.CAMPANHAS")]
    [InlineData("bot", "BOT.CAMPANHAS")]
    [InlineData("bot.envios-x", "BOT.CAMPANHAS")]
    [InlineData("auth.envios.x", "BOT.CAMPANHAS")]
    [InlineData("bot.envios.x\n", "BOT.CAMPANHAS")]
    public void CriarDeProduto_ChaveForaDoPadraoOuDoPrefixo_ValidacaoNaChave(string chave, string modulo) =>
        Criar(chave, modulo).Error!.Campos.Should().ContainKey("chave");

    [Fact]
    public void CriarDeProduto_ProdutoNovo_ChaveComOPrefixoEmMinusculo()
    {
        Criar("agro.colheita.limite", "AGRO.CORE").Value.Chave.Should().Be("agro.colheita.limite");
        Criar("bot.colheita.limite", "AGRO.CORE").Error!.Campos.Should().ContainKey("chave");
    }

    [Fact]
    public void CriarDeProduto_ModuloDoBackoffice_RegraNegocio() =>
        Criar("auth.x.y", "BACKOFFICE.AUTH").Error!.Code.Should().Be(Error.Codigos.RegraNegocio);

    [Fact]
    public void CriarDeProduto_EscoposSemSistema_Validacao() =>
        Criar(escopos: [EscopoParametro.Empresa]).Error!.Campos.Should().ContainKey("escoposPermitidos");

    [Fact]
    public void CriarDeProduto_PadraoForaDaFaixaOuDoTipo()
    {
        Criar(padrao: "300").Error!.Code.Should().Be(Error.Codigos.ParametroForaDaFaixa);
        Criar(padrao: "\"cem\"").Error!.Code.Should().Be(Error.Codigos.Validacao);
        Criar(minimo: 10, maximo: 5).Error!.Campos.Should().ContainKey("minimo");
    }

    [Fact]
    public void Editar_DizOQueMudou()
    {
        var definicao = Criar().Value;

        var descricao = definicao.Editar("Outra descrição", "100", 50, 200, null, _todos, []).Value;
        var padrao = definicao.Editar("Outra descrição", "120", 50, 200, null, _todos, []).Value;
        var escopos = definicao.Editar("Outra descrição", "120", 50, 200, null, [EscopoParametro.Sistema, EscopoParametro.Empresa], []).Value;

        descricao.Should().Be(new MudancaDefinicao(PadraoMudou: false, EscoposMudaram: false));
        padrao.Should().Be(new MudancaDefinicao(PadraoMudou: true, EscoposMudaram: false));
        escopos.Should().Be(new MudancaDefinicao(PadraoMudou: false, EscoposMudaram: true));
        definicao.ValorPadrao.Should().Be("120");
        definicao.Descricao.Should().Be("Outra descrição");
    }

    [Fact]
    public void Editar_ValorGravadoForaDaFaixaNovaOuEmEscopoRetirado_ConflitoComOsEscoposSemMudar()
    {
        var definicao = Criar().Value;
        ValorGravado[] valores = [new(EscopoParametro.Plano, "BOT_INICIAL", "180"), new(EscopoParametro.Empresa, "PILOTO", "90")];

        var faixa = definicao.Editar("x", "100", 50, 150, null, _todos, valores);
        var escopo = definicao.Editar("x", "100", 50, 200, null, [EscopoParametro.Sistema, EscopoParametro.Plano], valores);

        faixa.Error!.Code.Should().Be(Error.Codigos.Conflito);
        faixa.Error.Message.Should().Contain("Plano BOT_INICIAL").And.NotContain("PILOTO");
        escopo.Error!.Code.Should().Be(Error.Codigos.Conflito);
        escopo.Error.Message.Should().Contain("Empresa PILOTO");
        definicao.Maximo.Should().Be(200);
        definicao.Descricao.Should().Be("Bloqueio de envios");
    }

    [Fact]
    public void Editar_SemSistemaOuDefinicaoAuth_Recusa()
    {
        Criar().Value.Editar("x", "100", 50, 200, null, [EscopoParametro.Empresa], []).Error!.Code.Should().Be(Error.Codigos.Validacao);

        var auth = ParametroDefinicao.Criar(Guid.NewGuid(), "auth.convite.validadeHoras", TipoParametro.Int, "72", "BACKOFFICE.AUTH",
            [EscopoParametro.Sistema, EscopoParametro.Empresa], "Convite", 1, 168, somenteStaff: true);
        auth.Editar("x", "72", 1, 168, null, [EscopoParametro.Sistema, EscopoParametro.Empresa], []).Error!.Code
            .Should().Be(Error.Codigos.RegraNegocio);
    }

    [Fact]
    public void Valor_NoPlano_QuandoPermitido_UnidadeNunca()
    {
        var definicao = Criar().Value;
        var soEmpresa = Criar("bot.envios.outro", escopos: [EscopoParametro.Sistema, EscopoParametro.Empresa]).Value;
        var comUnidade = Criar("bot.envios.unidade", escopos: [EscopoParametro.Sistema, EscopoParametro.Unidade]).Value;

        ParametroValor.Criar(definicao, EscopoParametro.Plano, Guid.CreateVersion7(), "120", _agora).IsSuccess.Should().BeTrue();
        ParametroValor.Criar(soEmpresa, EscopoParametro.Plano, Guid.CreateVersion7(), "120", _agora).Error!.Code
            .Should().Be(Error.Codigos.RegraNegocio);
        ParametroValor.Criar(comUnidade, EscopoParametro.Unidade, Guid.CreateVersion7(), "120", _agora).Error!.Code
            .Should().Be(Error.Codigos.RegraNegocio, "o nível Unidade fica no CRM");
    }
}

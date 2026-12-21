using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>T004 (spec 007, research R1, data-model): agregado Plano.</summary>
public sealed class PlanoTests
{
    internal static readonly DateTimeOffset Agora = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    internal static readonly ProdutoTarsys Bot = new(ProdutoTarsys.TarsysBot, "TarsysBot", licenciavel: true, "BOT.");
    internal static readonly ProdutoTarsys Crm = new(ProdutoTarsys.Crm, "Tarsys CRM", licenciavel: true, "CRM.");
    private static readonly ProdutoTarsys _backoffice = new(ProdutoTarsys.Backoffice, "Backoffice", licenciavel: false, "BACKOFFICE.");

    internal static readonly string[] ModulosBot = ["BOT.CORE", "BOT.ATENDIMENTO", "BOT.AUTOMACOES", "BOT.CAMPANHAS", "BOT.FLUXOS"];

    internal static Plano Inicial(ProdutoTarsys? produto = null, string codigo = "BOT_INICIAL") =>
        Plano.Criar(produto ?? Bot, codigo, "Bot inicial", null, ["BOT.CORE", "BOT.AUTOMACOES"], ModulosBot,
            new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 2 }, Agora).Value;

    [Fact]
    public void Criar_GravaOsDados()
    {
        var plano = Plano.Criar(Bot, "BOT_INICIAL", " Bot inicial ", " Para começar ", ["BOT.AUTOMACOES", "BOT.CORE"], ModulosBot,
            new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 2, [CatalogoLimites.MaxInstancias] = 1 }, Agora).Value;

        plano.Produto.Should().Be(ProdutoTarsys.TarsysBot);
        plano.Codigo.Should().Be("BOT_INICIAL");
        plano.Nome.Should().Be("Bot inicial");
        plano.Descricao.Should().Be("Para começar");
        plano.Situacao.Should().Be(SituacaoPlano.Ativo);
        plano.Modulos.Should().Equal("BOT.AUTOMACOES", "BOT.CORE");
        plano.Limites.Should().BeEquivalentTo(new Dictionary<string, int> { ["MaxUsuarios"] = 2, ["MaxInstancias"] = 1 });
        plano.CriadoEm.Should().Be(Agora);
    }

    [Theory]
    [InlineData("bot_inicial")]
    [InlineData("1PLANO")]
    [InlineData("B")]
    [InlineData("BOT INICIAL")]
    [InlineData("")]
    public void Criar_CodigoForaDoPadrao_ValidacaoNoCodigo(string codigo)
    {
        var resultado = Plano.Criar(Bot, codigo, "Nome", null, ["BOT.CORE"], ModulosBot, null, Agora);

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
        resultado.Error.Campos.Should().ContainKey("codigo");
    }

    [Fact]
    public void Criar_NomeVazio_Validacao() =>
        Plano.Criar(Bot, "BOT_X", "  ", null, ["BOT.CORE"], ModulosBot, null, Agora).Error!.Campos.Should().ContainKey("nome");

    [Fact]
    public void Criar_ProdutoNaoLicenciavel_RegraNegocio() =>
        Plano.Criar(_backoffice, "BO_X", "Nome", null, ["BOT.CORE"], ModulosBot, null, Agora).Error!.Code
            .Should().Be(Error.Codigos.RegraNegocio);

    [Fact]
    public void Criar_ModuloDeOutroProdutoOuSemCore_ValidacaoEmModulos()
    {
        Plano.Criar(Bot, "BOT_X", "Nome", null, ["BOT.CORE", "CRM.FUNIL"], ModulosBot, null, Agora).Error!.Campos
            .Should().ContainKey("modulos");
        Plano.Criar(Bot, "BOT_X", "Nome", null, ["BOT.AUTOMACOES"], ModulosBot, null, Agora).Error!.Campos
            .Should().ContainKey("modulos");
    }

    [Fact]
    public void Criar_LimiteForaDoCatalogo_Validacao() =>
        Plano.Criar(Bot, "BOT_X", "Nome", null, ["BOT.CORE"], ModulosBot, new Dictionary<string, int> { ["MaxContatos"] = 1 }, Agora)
            .Error!.Campos.Should().ContainKey("limites.MaxContatos");

    [Fact]
    public void Editar_MudaNomeModulosELimites_DizSeAConfiguracaoMudou()
    {
        var plano = Inicial();

        var soNome = plano.Editar(Bot, "Bot inicial 2", "x", ["BOT.CORE", "BOT.AUTOMACOES"], ModulosBot,
            new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 2 }, Agora.AddHours(1));
        var limites = plano.Editar(Bot, "Bot inicial 2", "x", ["BOT.CORE", "BOT.AUTOMACOES"], ModulosBot,
            new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 3 }, Agora.AddHours(2));
        var modulos = plano.Editar(Bot, "Bot inicial 2", "x", ["BOT.CORE"], ModulosBot,
            new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 3 }, Agora.AddHours(3));

        soNome.Value.Should().BeFalse("nome e descrição não vão na configuração");
        limites.Value.Should().BeTrue();
        modulos.Value.Should().BeTrue();
        plano.Nome.Should().Be("Bot inicial 2");
        plano.Modulos.Should().Equal("BOT.CORE");
        plano.Limites[CatalogoLimites.MaxUsuarios].Should().Be(3);
        plano.Codigo.Should().Be("BOT_INICIAL");
        plano.AlteradoEm.Should().Be(Agora.AddHours(3));
    }

    [Fact]
    public void Editar_Invalido_NaoMudaNada()
    {
        var plano = Inicial();

        plano.Editar(Bot, "Outro", null, ["BOT.AUTOMACOES"], ModulosBot, null, Agora).IsSuccess.Should().BeFalse();

        plano.Nome.Should().Be("Bot inicial");
        plano.Modulos.Should().Equal("BOT.AUTOMACOES", "BOT.CORE");
    }

    [Fact]
    public void ArquivarEReativar_NaMesmaSituacao_Conflito()
    {
        var plano = Inicial();

        plano.Reativar(Agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
        plano.Arquivar(Agora).IsSuccess.Should().BeTrue();
        plano.Situacao.Should().Be(SituacaoPlano.Arquivado);
        plano.Arquivar(Agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
        plano.Reativar(Agora).IsSuccess.Should().BeTrue();
        plano.Situacao.Should().Be(SituacaoPlano.Ativo);
    }
}

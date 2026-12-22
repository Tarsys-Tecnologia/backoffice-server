using AwesomeAssertions;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>US8 (spec 003, T074): token de serviço do crm-api e do bot-api.</summary>
public sealed class EmitirTokenServicoHandlerTests
{
    private readonly IParametros _parametros = Substitute.For<IParametros>();

    private readonly ICatalogoProdutos _catalogo = Substitute.For<ICatalogoProdutos>();

    public EmitirTokenServicoHandlerTests()
    {
        _parametros.ObterAsync<int>(ParametrosAuth.TokenAcessoMinutos, null, Arg.Any<CancellationToken>()).Returns(10);
        _catalogo.ObterAsync("CRM", Arg.Any<CancellationToken>()).Returns(new ProdutoCatalogo("CRM", "CRM", true, "CRM."));
        _catalogo.ObterAsync("TARSYSBOT", Arg.Any<CancellationToken>()).Returns(new ProdutoCatalogo("TARSYSBOT", "Bot", true, "BOT."));
    }

    [Theory]
    [InlineData("crm-api")]
    [InlineData("bot-api")]
    public async Task ClienteDeServico_BackofficeComEscopoDeConfiguracaoEValidadeDoSistema(string cliente)
    {
        var resultado = await new EmitirTokenServicoHandler(_parametros, new ClientesDeTeste(), _catalogo).Handle(new EmitirTokenServicoQuery(cliente), CancellationToken.None);

        resultado.Value.Audiencia.Should().Be("BACKOFFICE");
        resultado.Value.Escopos.Should().Equal("backoffice.configuracao");
        resultado.Value.ValidadeAccessToken.Should().Be(TimeSpan.FromMinutes(10));
    }

    [Theory]
    [InlineData("crm-web")]
    [InlineData("backoffice-web")]
    [InlineData("outro")]
    public async Task OutroCliente_Proibido(string cliente)
    {
        var resultado = await new EmitirTokenServicoHandler(_parametros, new ClientesDeTeste(), _catalogo).Handle(new EmitirTokenServicoQuery(cliente), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.Proibido);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProdutoDoServicoForaDoCatalogoOuNaoLicenciavel_Proibido(bool existeNaoLicenciavel)
    {
        _catalogo.ObterAsync("CRM", Arg.Any<CancellationToken>())
            .Returns(existeNaoLicenciavel ? new ProdutoCatalogo("CRM", "CRM", false, "CRM.") : null);

        var resultado = await new EmitirTokenServicoHandler(_parametros, new ClientesDeTeste(), _catalogo).Handle(new EmitirTokenServicoQuery("crm-api"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.Proibido);
    }
}

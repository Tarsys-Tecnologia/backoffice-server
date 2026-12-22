using AwesomeAssertions;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>US8 (spec 003, T074): token de serviço do crm-api e do bot-api.</summary>
public sealed class EmitirTokenServicoHandlerTests
{
    private readonly IParametros _parametros = Substitute.For<IParametros>();

    public EmitirTokenServicoHandlerTests() =>
        _parametros.ObterAsync<int>(ParametrosAuth.TokenAcessoMinutos, null, Arg.Any<CancellationToken>()).Returns(10);

    [Theory]
    [InlineData("crm-api")]
    [InlineData("bot-api")]
    public async Task ClienteDeServico_BackofficeComEscopoDeConfiguracaoEValidadeDoSistema(string cliente)
    {
        var resultado = await new EmitirTokenServicoHandler(_parametros, new ClientesDeTeste()).Handle(new EmitirTokenServicoQuery(cliente), CancellationToken.None);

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
        var resultado = await new EmitirTokenServicoHandler(_parametros, new ClientesDeTeste()).Handle(new EmitirTokenServicoQuery(cliente), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.Proibido);
    }
}

using AwesomeAssertions;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;
using Tarsys.Backoffice.Application.Identidade.Features.Integracao;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Integracao;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>US8 (spec 003, T074): token de serviço do crm-api e do bot-api.</summary>
public sealed class EmitirTokenServicoHandlerTests
{
    private readonly IParametros _parametros = Substitute.For<IParametros>();

    private readonly ICatalogoProdutos _catalogo = Substitute.For<ICatalogoProdutos>();

    private readonly ICredenciaisIntegracaoRepositorio _credenciais = Substitute.For<ICredenciaisIntegracaoRepositorio>();

    private readonly IGestaoConsulta _gestao = Substitute.For<IGestaoConsulta>();

    private EmitirTokenServicoHandler Handler() => new(_parametros, new ClientesDeTeste(), _catalogo, _credenciais, _gestao);

    public EmitirTokenServicoHandlerTests()
    {
        _parametros.ObterAsync<int>(ParametrosAuth.TokenAcessoMinutos, null, Arg.Any<CancellationToken>()).Returns(10);
        _catalogo.ObterAsync("CRM", Arg.Any<CancellationToken>()).Returns(new ProdutoCatalogo("CRM", "CRM", true, "CRM."));
        _catalogo.ObterAsync("TARSYSBOT", Arg.Any<CancellationToken>()).Returns(new ProdutoCatalogo("TARSYSBOT", "Bot", true, "BOT."));
    }

    private static readonly Guid _empresaId = Guid.NewGuid();

    private void Credencial(string clientId, bool revogada = false, bool empresaAtiva = true, bool empresaExiste = true)
    {
        var credencial = CredencialIntegracao.Criar(_empresaId, "TARSYSBOT", clientId, "Bot do piloto", null, DateTimeOffset.UtcNow);
        if (revogada)
        {
            credencial.Revogar(null, DateTimeOffset.UtcNow);
        }

        _credenciais.ObterPorClientIdAsync(clientId, Arg.Any<CancellationToken>()).Returns(credencial);
        _gestao.ObterEmpresaAsync(_empresaId, Arg.Any<CancellationToken>())
            .Returns(empresaExiste ? new EmpresaConsulta(_empresaId, "E1", "Empresa", empresaAtiva) : null);
    }

    [Fact]
    public async Task CredencialAtivaDeEmpresaAtiva_AudienciaDoProdutoEscopoDeIntegracaoETenant()
    {
        Credencial("int-tarsysbot-abc");

        var resultado = await Handler().Handle(new EmitirTokenServicoQuery("int-tarsysbot-abc"), CancellationToken.None);

        resultado.Value.Should().BeEquivalentTo(new DadosTokenServico("TARSYSBOT", ["tarsysbot.integracao"], TimeSpan.FromMinutes(10), _empresaId));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task CredencialDeEmpresaDesativadaOuInexistente_EmpresaInativa(bool empresaAtiva, bool empresaExiste)
    {
        Credencial("int-tarsysbot-abc", empresaAtiva: empresaAtiva, empresaExiste: empresaExiste);

        var resultado = await Handler().Handle(new EmitirTokenServicoQuery("int-tarsysbot-abc"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(ClientesServico.EmpresaInativa);
    }

    [Fact]
    public async Task CredencialRevogada_InvalidClient()
    {
        Credencial("int-tarsysbot-abc", revogada: true);

        var resultado = await Handler().Handle(new EmitirTokenServicoQuery("int-tarsysbot-abc"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(ClientesServico.CredencialRevogada);
    }

    [Theory]
    [InlineData("crm-api")]
    [InlineData("bot-api")]
    public async Task ClienteDeServico_BackofficeComEscopoDeConfiguracaoEValidadeDoSistema(string cliente)
    {
        var resultado = await Handler().Handle(new EmitirTokenServicoQuery(cliente), CancellationToken.None);

        resultado.Value.Audiencia.Should().Be("BACKOFFICE");
        resultado.Value.Escopos.Should().Equal("backoffice.configuracao");
        resultado.Value.EmpresaId.Should().BeNull();
        resultado.Value.ValidadeAccessToken.Should().Be(TimeSpan.FromMinutes(10));
    }

    [Theory]
    [InlineData("crm-web")]
    [InlineData("backoffice-web")]
    [InlineData("outro")]
    public async Task OutroCliente_Proibido(string cliente)
    {
        var resultado = await Handler().Handle(new EmitirTokenServicoQuery(cliente), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.Proibido);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProdutoDoServicoForaDoCatalogoOuNaoLicenciavel_Proibido(bool existeNaoLicenciavel)
    {
        _catalogo.ObterAsync("CRM", Arg.Any<CancellationToken>())
            .Returns(existeNaoLicenciavel ? new ProdutoCatalogo("CRM", "CRM", false, "CRM.") : null);

        var resultado = await Handler().Handle(new EmitirTokenServicoQuery("crm-api"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.Proibido);
    }
}

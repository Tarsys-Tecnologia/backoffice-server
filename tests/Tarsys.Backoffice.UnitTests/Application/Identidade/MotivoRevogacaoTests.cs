using AwesomeAssertions;
using Tarsys.Backoffice.Application.Identidade;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>T008 (spec 004, research R6, R7): motivo do evento <c>AcessoRevogado</c>, <c>revogadoEm</c> e destinos.</summary>
public sealed class MotivoRevogacaoTests
{
    [Theory]
    [InlineData(MotivoRevogacao.AcessoDesativado, "Desativado")]
    [InlineData(MotivoRevogacao.AcessoAlterado, "Alterado")]
    [InlineData(MotivoRevogacao.SenhaProvisoria, "SenhaAlterada")]
    [InlineData(MotivoRevogacao.SenhaTrocada, "SenhaAlterada")]
    [InlineData(MotivoRevogacao.SenhaRedefinida, "SenhaAlterada")]
    public void MotivoDoEvento_MapaDaVisao92(MotivoRevogacao motivo, string esperado) =>
        RevogacaoProdutos.MotivoDoEvento(motivo).Should().Be(esperado);

    [Fact]
    public void MotivoDoEvento_TodoMotivoTemMapa() =>
        Enum.GetValues<MotivoRevogacao>().Select(RevogacaoProdutos.MotivoDoEvento).Should().OnlyContain(m => m.Length > 0);

    [Theory]
    [InlineData("2026-12-06T14:30:12.999+00:00", "2026-12-06T14:30:12Z")]
    [InlineData("2026-12-06T14:30:12.000+00:00", "2026-12-06T14:30:12Z")]
    [InlineData("2026-12-06T11:30:12.483-03:00", "2026-12-06T14:30:12Z")]
    public void RevogadoEm_UtcTruncadoParaBaixoSemFracao(string agora, string esperado) =>
        RevogacaoProdutos.RevogadoEm(DateTimeOffset.Parse(agora, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(esperado);

    [Fact]
    public void Destinos_SoProdutosDeCliente_SemRepetir() =>
        RevogacaoProdutos.Destinos(["CRM", "BACKOFFICE", "TARSYSBOT", "CRM"]).Should().Equal("CRM", "TARSYSBOT");
}

using AwesomeAssertions;
using Tarsys.Backoffice.Infrastructure.Outbox;

namespace Tarsys.Backoffice.UnitTests.Infrastructure;

/// <summary>FR-011, research R7: assinatura igual à do transporte do CRM.</summary>
public sealed class AssinaturaWebhookTests
{
    // Vetor calculado fora do .NET (Node: crypto.createHmac('sha256', segredo).update(timestamp + '.' + corpo)).
    private const string _esperado = "sha256=4ff3f33f269a11d440f133167fe3ac8a69b27971c25e3998369047cf37695b9f";

    [Fact]
    public void Assinar_TimestampECorpo_GeraHmacSha256HexMinusculoComPrefixo()
    {
        var assinatura = AssinaturaWebhook.Assinar("segredo-de-teste", 1795376400, """{"eventId":"abc"}""");

        assinatura.Should().Be(_esperado);
    }

    [Fact]
    public void Validar_AssinaturaCorreta_RetornaVerdadeiro()
    {
        AssinaturaWebhook.Validar("segredo-de-teste", 1795376400, """{"eventId":"abc"}""", _esperado).Should().BeTrue();
    }

    [Fact]
    public void Validar_CorpoAlterado_RetornaFalso()
    {
        AssinaturaWebhook.Validar("segredo-de-teste", 1795376400, """{"eventId":"abd"}""", _esperado).Should().BeFalse();
    }
}

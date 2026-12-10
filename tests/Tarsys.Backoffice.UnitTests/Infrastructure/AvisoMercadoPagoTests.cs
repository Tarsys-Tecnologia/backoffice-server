using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using Tarsys.Backoffice.Infrastructure.Pagamentos;

namespace Tarsys.Backoffice.UnitTests.Infrastructure;

/// <summary>T007 (spec 008, research R7): autenticidade do aviso do Mercado Pago (HMAC-SHA256 do manifesto).</summary>
public sealed class AvisoMercadoPagoTests
{
    private const string _segredo = "segredo-de-aviso-de-teste";
    private const string _requestId = "6f1d6b3e-0000-4000-8000-000000000001";
    private static readonly DateTimeOffset _agora = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);

    private static string Hex(string manifesto) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(_segredo), Encoding.UTF8.GetBytes(manifesto)));

    private static string Cabecalho(string ts, string v1) => $"ts={ts},v1={v1}";

    [Fact]
    public void Manifesto_ComTodasAsPartes_DataIdAlfanumericoEmMinusculas() =>
        AvisoMercadoPago.Manifesto("ORD01ABC", _requestId, "1765378800").Should()
            .Be($"id:ord01abc;request-id:{_requestId};ts:1765378800;");

    [Fact]
    public void Manifesto_PartesAusentes_SaoOmitidas()
    {
        AvisoMercadoPago.Manifesto(null, null, "1").Should().Be("ts:1;");
        AvisoMercadoPago.Manifesto("ord-1", null, "1").Should().Be("id:ord-1;ts:1;");
    }

    [Fact]
    public void Autentico_AssinaturaCertaEmSegundos()
    {
        var ts = _agora.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var v1 = Hex(AvisoMercadoPago.Manifesto("ORD01", _requestId, ts));

        AvisoMercadoPago.Autentico(Cabecalho(ts, v1), _requestId, "ORD01", _segredo, _agora).Should().BeTrue();
    }

    [Fact]
    public void Autentico_AssinaturaCertaEmMilissegundos()
    {
        var ts = _agora.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var v1 = Hex(AvisoMercadoPago.Manifesto("ORD01", _requestId, ts));

        AvisoMercadoPago.Autentico(Cabecalho(ts, v1), _requestId, "ORD01", _segredo, _agora).Should().BeTrue();
    }

    [Fact]
    public void Assinar_GeraOMesmoV1QueOMercadoPago()
    {
        var ts = _agora.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);

        AvisoMercadoPago.Assinar(_segredo, "ORD01", _requestId, ts).Should().Be(Cabecalho(ts, Hex(AvisoMercadoPago.Manifesto("ORD01", _requestId, ts))));
    }

    [Theory]
    [InlineData("outro-id")]
    [InlineData(null)]
    public void Autentico_DadoDiferenteDoAssinado_Falso(string? dataId)
    {
        var ts = _agora.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var v1 = Hex(AvisoMercadoPago.Manifesto("ORD01", _requestId, ts));

        AvisoMercadoPago.Autentico(Cabecalho(ts, v1), _requestId, dataId, _segredo, _agora).Should().BeFalse();
    }

    [Theory]
    [InlineData("ts=1765378800")]
    [InlineData("v1=abc")]
    [InlineData("ts=abc,v1=00")]
    [InlineData("")]
    [InlineData(null)]
    public void Autentico_CabecalhoIncompletoOuMalFormado_Falso(string? cabecalho) =>
        AvisoMercadoPago.Autentico(cabecalho, _requestId, "ORD01", _segredo, _agora).Should().BeFalse();

    [Fact]
    public void Autentico_V1NaoHexadecimal_Falso()
    {
        var ts = _agora.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);

        AvisoMercadoPago.Autentico(Cabecalho(ts, "zz-nao-hex"), _requestId, "ORD01", _segredo, _agora).Should().BeFalse();
    }

    [Theory]
    [InlineData(-11)]
    [InlineData(11)]
    public void Autentico_ForaDaJanelaDeDezMinutos_Falso(int minutos)
    {
        var ts = _agora.AddMinutes(minutos).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var v1 = Hex(AvisoMercadoPago.Manifesto("ORD01", _requestId, ts));

        AvisoMercadoPago.Autentico(Cabecalho(ts, v1), _requestId, "ORD01", _segredo, _agora).Should().BeFalse();
    }

    [Fact]
    public void Autentico_SegredoVazio_SempreFalso()
    {
        var ts = _agora.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var v1 = Convert.ToHexStringLower(HMACSHA256.HashData(Array.Empty<byte>(), Encoding.UTF8.GetBytes(AvisoMercadoPago.Manifesto("ORD01", _requestId, ts))));

        AvisoMercadoPago.Autentico(Cabecalho(ts, v1), _requestId, "ORD01", "", _agora).Should().BeFalse();
    }
}

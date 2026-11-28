using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Tarsys.Backoffice.Infrastructure.Outbox;

/// <summary>
/// Assinatura do transporte de webhook do CRM: <c>sha256=</c> + hex(HMAC_SHA256(segredo, timestamp + "." + corpoBruto)).
/// </summary>
public static class AssinaturaWebhook
{
    public static string Assinar(string segredo, long timestamp, string corpo)
    {
        ArgumentException.ThrowIfNullOrEmpty(segredo);
        ArgumentNullException.ThrowIfNull(corpo);
        var mensagem = Encoding.UTF8.GetBytes(timestamp.ToString(CultureInfo.InvariantCulture) + "." + corpo);
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredo), mensagem);
        return "sha256=" + Convert.ToHexStringLower(hash);
    }

    /// <summary>Comparação em tempo constante, como o receptor deve fazer.</summary>
    public static bool Validar(string segredo, long timestamp, string corpo, string assinatura)
    {
        ArgumentNullException.ThrowIfNull(assinatura);
        var esperado = Encoding.ASCII.GetBytes(Assinar(segredo, timestamp, corpo));
        return CryptographicOperations.FixedTimeEquals(esperado, Encoding.ASCII.GetBytes(assinatura));
    }
}

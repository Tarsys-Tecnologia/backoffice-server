using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Tarsys.Backoffice.Infrastructure.Pagamentos;

/// <summary>
/// Autenticidade do aviso do Mercado Pago (spec 008, research R7; mesmo algoritmo do NexusBot): <c>x-signature</c> com
/// <c>ts</c> e <c>v1</c>, HMAC-SHA256 com a assinatura secreta sobre o manifesto
/// <c>id:{data.id};request-id:{x-request-id};ts:{ts};</c> (partes ausentes omitidas; <c>data.id</c> alfanumérico em
/// minúsculas), comparação em tempo constante e janela de 10 minutos contra replay.
/// </summary>
public static class AvisoMercadoPago
{
    public static readonly TimeSpan Janela = TimeSpan.FromMinutes(10);

    public static string Manifesto(string? dataId, string? requestId, string ts)
    {
        var manifesto = new StringBuilder();
        if (!string.IsNullOrEmpty(dataId))
        {
            manifesto.Append("id:").Append(dataId.All(char.IsAsciiLetterOrDigit) ? dataId.ToLowerInvariant() : dataId).Append(';');
        }

        if (!string.IsNullOrEmpty(requestId))
        {
            manifesto.Append("request-id:").Append(requestId).Append(';');
        }

        return manifesto.Append("ts:").Append(ts).Append(';').ToString();
    }

    /// <summary>Cabeçalho <c>x-signature</c> como o Mercado Pago monta (usado pelo gateway falso dos testes).</summary>
    public static string Assinar(string segredo, string? dataId, string? requestId, string ts)
    {
        ArgumentNullException.ThrowIfNull(segredo);
        return $"ts={ts},v1={Convert.ToHexStringLower(Hmac(segredo, Manifesto(dataId, requestId, ts)))}";
    }

    public static bool Autentico(string? assinatura, string? requestId, string? dataId, string? segredo, DateTimeOffset agora)
    {
        if (string.IsNullOrEmpty(segredo) || string.IsNullOrWhiteSpace(assinatura))
        {
            return false;
        }

        string? ts = null, v1 = null;
        foreach (var parte in assinatura.Split(','))
        {
            var par = parte.Split('=', 2, StringSplitOptions.TrimEntries);
            if (par.Length == 2 && par[0] == "ts")
            {
                ts = par[1];
            }
            else if (par.Length == 2 && par[0] == "v1")
            {
                v1 = par[1];
            }
        }

        if (ts is null || v1 is null || !long.TryParse(ts, NumberStyles.None, CultureInfo.InvariantCulture, out var valor) || valor <= 0)
        {
            return false;
        }

        // O Mercado Pago já mandou o ts em segundos e hoje manda em milissegundos.
        var assinadoEm = valor < 100_000_000_000 ? DateTimeOffset.FromUnixTimeSeconds(valor) : DateTimeOffset.FromUnixTimeMilliseconds(valor);
        if ((agora - assinadoEm).Duration() > Janela)
        {
            return false;
        }

        byte[] recebido;
        try
        {
            recebido = Convert.FromHexString(v1);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Hmac(segredo, Manifesto(dataId, requestId, ts)), recebido);
    }

    private static byte[] Hmac(string segredo, string manifesto) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredo), Encoding.UTF8.GetBytes(manifesto));
}

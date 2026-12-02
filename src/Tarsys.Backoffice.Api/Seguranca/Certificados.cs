using System.Security.Cryptography.X509Certificates;

namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>
/// Certificados por configuração (PFX em base64 + senha, vindos de secret; research R3 e R12 da spec 003).
/// Seção no formato <c>{ "Pfx": "...", "Senha": "..." }</c> ou lista delas.
/// </summary>
public static class Certificados
{
    public static IReadOnlyList<X509Certificate2> Lista(IConfigurationSection secao)
    {
        ArgumentNullException.ThrowIfNull(secao);
        return secao.GetChildren().Select(Um).OfType<X509Certificate2>().ToList();
    }

    public static X509Certificate2? Um(IConfigurationSection secao)
    {
        ArgumentNullException.ThrowIfNull(secao);
        var pfx = secao["Pfx"];
        return string.IsNullOrWhiteSpace(pfx)
            ? null
            : X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(pfx), secao["Senha"], X509KeyStorageFlags.EphemeralKeySet);
    }

    /// <summary>Development e Testes podem rodar sem certificado (chaves efêmeras); Staging e Production não.</summary>
    public static bool ExigeCertificados(IHostEnvironment ambiente)
    {
        ArgumentNullException.ThrowIfNull(ambiente);
        return !ambiente.IsDevelopment() && !ambiente.IsEnvironment("Testes");
    }
}

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Oidc;

/// <summary>T012 (spec 003, FR-015, FR-032): descoberta OIDC e chaves públicas, com rotação de certificado.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class DescobertaTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static (string Pfx, string Thumbprint) Certificado(string nome)
    {
        using var rsa = RSA.Create(2048);
        var pedido = new CertificateRequest($"CN={nome}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        pedido.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, critical: true));
        using var certificado = pedido.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        return (Convert.ToBase64String(certificado.Export(X509ContentType.Pfx, "senha-teste")), certificado.Thumbprint);
    }

    [Fact]
    public async Task Descoberta_EmissorDoAmbienteEEndpoints()
    {
        using var json = JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/.well-known/openid-configuration", Ct));
        var raiz = json.RootElement;

        raiz.GetProperty("issuer").GetString().Should().Be(BackofficeFactory.EmissorTeste);
        raiz.GetProperty("authorization_endpoint").GetString().Should().EndWith("/connect/authorize");
        raiz.GetProperty("token_endpoint").GetString().Should().EndWith("/connect/token");
        raiz.GetProperty("end_session_endpoint").GetString().Should().EndWith("/connect/logout");
        raiz.GetProperty("revocation_endpoint").GetString().Should().EndWith("/connect/revoke");
        raiz.GetProperty("jwks_uri").GetString().Should().EndWith("/.well-known/jwks");
        raiz.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(e => e.GetString()).Should().Equal("S256");
        raiz.GetProperty("grant_types_supported").EnumerateArray().Select(e => e.GetString())
            .Should().Contain(["authorization_code", "refresh_token", "client_credentials"]);
    }

    [Fact]
    public async Task Jwks_ComDoisCertificadosDeAssinatura_PublicaOsDois()
    {
        var (atual, digitalAtual) = Certificado("assinatura-atual");
        var (proximo, digitalProximo) = Certificado("assinatura-proxima");
        var (cripto, _) = Certificado("criptografia");
        await using var comCertificados = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Oidc:Certificados:Assinatura:0:Pfx", atual);
            b.UseSetting("Oidc:Certificados:Assinatura:0:Senha", "senha-teste");
            b.UseSetting("Oidc:Certificados:Assinatura:1:Pfx", proximo);
            b.UseSetting("Oidc:Certificados:Assinatura:1:Senha", "senha-teste");
            b.UseSetting("Oidc:Certificados:Criptografia:0:Pfx", cripto);
            b.UseSetting("Oidc:Certificados:Criptografia:0:Senha", "senha-teste");
        });

        using var json = JsonDocument.Parse(await comCertificados.CreateClient().GetStringAsync("/.well-known/jwks", Ct));
        var chaves = json.RootElement.GetProperty("keys").EnumerateArray().ToList();

        chaves.Should().HaveCount(2);
        chaves.Should().OnlyContain(k => k.GetProperty("use").GetString() == "sig");
        var digitais = chaves.Select(k => Convert.ToHexString(Base64UrlDecode(k.GetProperty("x5t").GetString()!))).ToList();
        digitais.Should().BeEquivalentTo([digitalAtual, digitalProximo]);
    }

    private static byte[] Base64UrlDecode(string valor)
    {
        var base64 = valor.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '='));
    }
}

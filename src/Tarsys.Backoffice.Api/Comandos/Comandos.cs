using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;

namespace Tarsys.Backoffice.Api.Comandos;

/// <summary>
/// Comandos de linha do mesmo executável da API (research R9 da spec 003): rodam e saem, sem subir o servidor.
/// <c>criar-staff --nome --usuario --email</c> e <c>gerar-certificado --nome</c>.
/// </summary>
public static class Comandos
{
    public static bool EhComando(string[] args) => args is ["criar-staff", ..] or ["gerar-certificado", ..];

    public static async Task<int> ExecutarAsync(IServiceProvider services, string[] args, TextWriter saida, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(saida);
        var opcoes = Opcoes(args);
        return args.FirstOrDefault() switch
        {
            "criar-staff" => await CriarStaffAsync(services, opcoes, saida, ct).ConfigureAwait(false),
            "gerar-certificado" => GerarCertificado(opcoes, saida),
            _ => Uso(saida),
        };
    }

    private static async Task<int> CriarStaffAsync(IServiceProvider services, Dictionary<string, string> opcoes, TextWriter saida, CancellationToken ct)
    {
        if (!opcoes.TryGetValue("nome", out var nome) || !opcoes.TryGetValue("usuario", out var usuario) || !opcoes.TryGetValue("email", out var email))
        {
            return Uso(saida);
        }

        await using var escopo = services.CreateAsyncScope();
        var resultado = await escopo.ServiceProvider.GetRequiredService<IDispatcher>()
            .Send(new CriarStaffCommand(nome, usuario, email), ct).ConfigureAwait(false);
        if (!resultado.IsSuccess)
        {
            await saida.WriteLineAsync($"Recusado ({resultado.Error!.Code}): {resultado.Error.Message}").ConfigureAwait(false);
            foreach (var (campo, mensagens) in resultado.Error.Campos)
            {
                await saida.WriteLineAsync($"  {campo}: {string.Join(' ', mensagens)}").ConfigureAwait(false);
            }

            return 1;
        }

        await saida.WriteLineAsync($"Staff criado ({resultado.Value.Situacao}). Convite enviado para {email}: defina a senha pelo link.").ConfigureAwait(false);
        return 0;
    }

    private static int GerarCertificado(Dictionary<string, string> opcoes, TextWriter saida)
    {
        var nome = opcoes.GetValueOrDefault("nome", "tarsys-backoffice");
        using var rsa = RSA.Create(3072);
        var pedido = new CertificateRequest($"CN={nome}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        pedido.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, critical: true));
        using var certificado = pedido.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(3));
        var senha = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        saida.WriteLine("Guarde os dois valores num secret do ambiente (nunca no repositório):");
        saida.WriteLine($"Pfx={Convert.ToBase64String(certificado.Export(X509ContentType.Pfx, senha))}");
        saida.WriteLine($"Senha={senha}");
        saida.WriteLine($"Vale até {certificado.NotAfter:yyyy-MM-dd}.");
        return 0;
    }

    private static int Uso(TextWriter saida)
    {
        saida.WriteLine("Uso:");
        saida.WriteLine("  criar-staff --nome \"Nome\" --usuario usuario --email email@exemplo.com");
        saida.WriteLine("  gerar-certificado --nome assinatura");
        return 2;
    }

    private static Dictionary<string, string> Opcoes(string[] args)
    {
        var opcoes = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i < args.Length - 1; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                opcoes[args[i][2..]] = args[i + 1];
            }
        }

        return opcoes;
    }
}

using System.Reflection;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Tarsys.Backoffice.Application.Identidade;

namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>Hash de senha do ASP.NET Core Identity (PBKDF2, formato V3), sem o <c>UserManager</c> (ADR-0014).</summary>
public sealed class HashSenhaIdentity : IHashSenha
{
    private static readonly PasswordHasher<Marcador> _hasher = new();
    private static readonly Marcador _marcador = new();

    public string Gerar(string senha)
    {
        ArgumentNullException.ThrowIfNull(senha);
        return _hasher.HashPassword(_marcador, senha);
    }

    public (bool Confere, string? NovoHash) Conferir(string hash, string senha)
    {
        ArgumentNullException.ThrowIfNull(hash);
        ArgumentNullException.ThrowIfNull(senha);
        return _hasher.VerifyHashedPassword(_marcador, hash, senha) switch
        {
            PasswordVerificationResult.Success => (true, null),
            PasswordVerificationResult.SuccessRehashNeeded => (true, Gerar(senha)),
            _ => (false, null),
        };
    }

    private sealed class Marcador;
}

/// <summary>Segredos com gerador criptográfico (research R7).</summary>
public sealed class GeradorSegredo : IGeradorSegredo
{
    // Sem l, o, 0 e 1, para a senha provisória ser lida em voz alta sem confusão.
    private const string _alfabetoProvisoria = "abcdefghijkmnpqrstuvwxyz23456789";

    public string Codigo() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    public string TokenLink() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public string SenhaProvisoria() => RandomNumberGenerator.GetString(_alfabetoProvisoria, 12);

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>Lista de senhas comuns embutida (research R6; origem e licença em <c>Recursos/LEIA-ME.md</c>).</summary>
public sealed class SenhasComunsEmbutidas : ISenhasComuns
{
    private const string _recurso = "Tarsys.Backoffice.Api.Recursos.senhas-comuns.txt";

    private readonly HashSet<string> _senhas;

    private SenhasComunsEmbutidas()
    {
        using var fluxo = Assembly.GetExecutingAssembly().GetManifestResourceStream(_recurso)
                          ?? throw new InvalidOperationException($"Recurso {_recurso} não embutido.");
        using var leitor = new StreamReader(fluxo);
        _senhas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (leitor.ReadLine() is { } linha)
        {
            if (linha.Length > 0)
            {
                _senhas.Add(linha);
            }
        }
    }

    public static SenhasComunsEmbutidas Instancia { get; } = new();

    public int Quantidade => _senhas.Count;

    public bool Contem(string senha) => senha is not null && _senhas.Contains(senha);
}

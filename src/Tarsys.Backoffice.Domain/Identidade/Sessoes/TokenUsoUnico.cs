using System.Security.Cryptography;
using System.Text;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Identidade.Sessoes;

public enum FinalidadeToken
{
    Convite,
    RedefinicaoSenha,
}

/// <summary>Link de uso único (convite ou redefinição de senha), guardado só como hash SHA-256 (research R7).</summary>
public sealed class TokenUsoUnico : Entity
{
    private TokenUsoUnico()
    {
    }

    public Guid AcessoId { get; private set; }
    public FinalidadeToken Finalidade { get; private set; }
    public string HashToken { get; private set; } = string.Empty;
    public DateTimeOffset ExpiraEm { get; private set; }
    public DateTimeOffset? UsadoEm { get; private set; }
    public DateTimeOffset? InvalidadoEm { get; private set; }

    public static TokenUsoUnico Criar(Guid acessoId, FinalidadeToken finalidade, string token, DateTimeOffset agora, TimeSpan validade) => new()
    {
        AcessoId = acessoId,
        Finalidade = finalidade,
        HashToken = Hash(token),
        ExpiraEm = agora + validade,
    };

    /// <summary>Hash do valor do link, usado para gravar e para procurar (índice único).</summary>
    public static string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    public bool Valido(DateTimeOffset agora) => UsadoEm is null && InvalidadoEm is null && agora < ExpiraEm;

    public Result<Unit> Usar(DateTimeOffset agora)
    {
        if (!Valido(agora))
        {
            return new Error(Error.Codigos.LinkInvalido, "Este link venceu ou já foi usado. Peça um novo.");
        }

        UsadoEm = agora;
        return Result<Unit>.Success(Unit.Value);
    }

    public void Invalidar(DateTimeOffset agora) => InvalidadoEm ??= agora;
}

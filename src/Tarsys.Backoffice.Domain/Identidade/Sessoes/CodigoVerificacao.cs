using System.Security.Cryptography;
using System.Text;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Identidade.Sessoes;

/// <summary>
/// Código de 6 dígitos do e-mail de uma sessão de login (visão §7.3, research R7). Guardado só como hash,
/// com o id do registro como sal; no máximo 5 tentativas; reenvio só depois de 60 s.
/// </summary>
public sealed class CodigoVerificacao : Entity
{
    public const int MaxTentativas = 5;
    public static readonly TimeSpan IntervaloReenvio = TimeSpan.FromSeconds(60);

    private CodigoVerificacao()
    {
    }

    public Guid SessaoLoginId { get; private set; }
    public string HashCodigo { get; private set; } = string.Empty;
    public DateTimeOffset ExpiraEm { get; private set; }
    public int Tentativas { get; private set; }
    public DateTimeOffset EnviadoEm { get; private set; }
    public DateTimeOffset? UsadoEm { get; private set; }

    public bool Esgotado => Tentativas >= MaxTentativas;

    public static CodigoVerificacao Criar(Guid sessaoLoginId, string codigo, DateTimeOffset agora, TimeSpan validade)
    {
        var registro = new CodigoVerificacao { SessaoLoginId = sessaoLoginId, ExpiraEm = agora + validade, EnviadoEm = agora };
        registro.HashCodigo = registro.Calcular(codigo);
        return registro;
    }

    public Result<Unit> Conferir(string? codigo, DateTimeOffset agora)
    {
        if (UsadoEm is not null || Esgotado || agora >= ExpiraEm)
        {
            return Invalido();
        }

        var esperado = Convert.FromHexString(HashCodigo);
        var informado = Convert.FromHexString(Calcular(codigo ?? string.Empty));
        if (!CryptographicOperations.FixedTimeEquals(esperado, informado))
        {
            Tentativas++;
            return Invalido();
        }

        UsadoEm = agora;
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Um código novo foi enviado: este deixa de valer.</summary>
    public void Invalidar(DateTimeOffset agora) => UsadoEm ??= agora;

    public TimeSpan EsperaParaReenvio(DateTimeOffset agora)
    {
        var espera = EnviadoEm + IntervaloReenvio - agora;
        return espera > TimeSpan.Zero ? espera : TimeSpan.Zero;
    }

    private string Calcular(string codigo) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Id:N}:{codigo}")));

    private static Error Invalido() => new(Error.Codigos.CodigoInvalido, "Código inválido ou vencido.");
}

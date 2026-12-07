using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Identidade.Suporte;

/// <summary>Situação calculada de uma sessão de suporte (spec 006, FR-006).</summary>
public enum SituacaoSessaoSuporte
{
    Ativa,
    Encerrada,
    Expirada,
}

/// <summary>Por que uma sessão de suporte terminou antes do prazo (spec 006, FR-005 e FR-015).</summary>
public enum MotivoEncerramentoSuporte
{
    Manual,
    AcessoDoStaffRevogado,
}

/// <summary>
/// Sessão de suporte do staff numa empresa cliente e num produto (spec 006, research R1; visão §7.6): motivo, prazo
/// fixo e encerramento antecipado. A situação é calculada pela hora; nenhum processo de fundo precisa rodar para vencer.
/// </summary>
public sealed class SessaoSuporte : Entity
{
    public const int MotivoMinimo = 10;
    public const int MotivoMaximo = 500;
    public const int NomeMaximo = 200;

    /// <summary>Produtos em que o staff entra em modo suporte (Q1): só os de cliente.</summary>
    public static readonly IReadOnlyList<string> Produtos = ["CRM", "TARSYSBOT"];

    private SessaoSuporte()
    {
    }

    public Guid StaffAcessoId { get; private set; }
    public string StaffNome { get; private set; } = string.Empty;
    public Guid EmpresaId { get; private set; }
    public string Produto { get; private set; } = string.Empty;
    public string Motivo { get; private set; } = string.Empty;
    public DateTimeOffset IniciadaEm { get; private set; }
    public DateTimeOffset FimPrevisto { get; private set; }
    public DateTimeOffset? EncerradaEm { get; private set; }
    public Guid? EncerradaPorAcessoId { get; private set; }
    public string? EncerradaPorNome { get; private set; }
    public MotivoEncerramentoSuporte? MotivoEncerramento { get; private set; }
    public uint Versao { get; private set; }

    public static Result<SessaoSuporte> Abrir(Guid staffAcessoId, string staffNome, Guid empresaId, string produto, string motivo,
        TimeSpan duracao, DateTimeOffset agora)
    {
        var texto = (motivo ?? string.Empty).Trim();
        if (texto.Length is < MotivoMinimo or > MotivoMaximo)
        {
            return Campo("motivo", $"O motivo precisa ter de {MotivoMinimo} a {MotivoMaximo} caracteres.");
        }

        if (!Produtos.Contains(produto, StringComparer.Ordinal))
        {
            return Campo("produto", "Produto: CRM ou TARSYSBOT.");
        }

        if (duracao <= TimeSpan.Zero)
        {
            return new Error(Error.Codigos.RegraNegocio, "A duração da sessão de suporte precisa ser positiva.");
        }

        var nome = (staffNome ?? string.Empty).Trim();
        return Result<SessaoSuporte>.Success(new SessaoSuporte
        {
            StaffAcessoId = staffAcessoId,
            StaffNome = nome.Length <= NomeMaximo ? nome : nome[..NomeMaximo],
            EmpresaId = empresaId,
            Produto = produto,
            Motivo = texto,
            IniciadaEm = agora,
            FimPrevisto = agora + duracao,
        });
    }

    public SituacaoSessaoSuporte Situacao(DateTimeOffset agora) =>
        EncerradaEm is not null ? SituacaoSessaoSuporte.Encerrada
        : agora < FimPrevisto ? SituacaoSessaoSuporte.Ativa
        : SituacaoSessaoSuporte.Expirada;

    /// <summary>Encerra antes do prazo. <paramref name="porAcessoId"/> nulo = encerrada pelo sistema (revogação do staff).</summary>
    public Result<Unit> Encerrar(Guid? porAcessoId, string? porNome, MotivoEncerramentoSuporte motivo, DateTimeOffset agora)
    {
        if (Situacao(agora) != SituacaoSessaoSuporte.Ativa)
        {
            return new Error(Error.Codigos.Conflito, "A sessão de suporte já está encerrada ou expirada.");
        }

        var nome = porNome?.Trim();
        EncerradaEm = agora;
        EncerradaPorAcessoId = porAcessoId;
        EncerradaPorNome = string.IsNullOrEmpty(nome) ? null : nome.Length <= NomeMaximo ? nome : nome[..NomeMaximo];
        MotivoEncerramento = motivo;
        return Result<Unit>.Success(Unit.Value);
    }

    private static Error Campo(string campo, string mensagem) =>
        Error.Validacao(new Dictionary<string, string[]> { [campo] = [mensagem] });
}

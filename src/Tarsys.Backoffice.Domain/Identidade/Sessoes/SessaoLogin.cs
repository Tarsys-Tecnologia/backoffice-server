using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Identidade.Sessoes;

/// <summary>Etapa que falta para concluir o login (visão §7.3).</summary>
public enum EtapaLogin
{
    CodigoEmail,
    TrocarSenha,
}

/// <summary>
/// A sessão em <c>login.tarsys.com.br</c> (research R4): liga as autorizações OIDC dos produtos abertos nela,
/// guarda a etapa pendente e as datas do ocioso e do máximo (research R5).
/// </summary>
public sealed class SessaoLogin : Entity
{
    public const string AmrSenha = "pwd";
    public const string AmrSenhaECodigo = "pwd otp";

    private SessaoLogin()
    {
    }

    public Guid AcessoId { get; private set; }
    public EtapaLogin? EtapaPendente { get; private set; }
    public string Amr { get; private set; } = AmrSenha;
    public DateTimeOffset IniciadaEm { get; private set; }
    public DateTimeOffset UltimaAtividadeEm { get; private set; }
    public DateTimeOffset? EncerradaEm { get; private set; }
    public string? Ip { get; private set; }
    public string? Navegador { get; private set; }

    public bool Concluida => EtapaPendente is null;

    public static SessaoLogin Iniciar(Guid acessoId, EtapaLogin? etapa, string? ip, string? navegador, DateTimeOffset agora) => new()
    {
        AcessoId = acessoId,
        EtapaPendente = etapa,
        IniciadaEm = agora,
        UltimaAtividadeEm = agora,
        Ip = Texto.Cortar(ip, 45),
        Navegador = Texto.Cortar(navegador, 300),
    };

    public void ConcluirCodigo(EtapaLogin? proxima) => (Amr, EtapaPendente) = (AmrSenhaECodigo, proxima);

    public void ConcluirTrocaDeSenha() => EtapaPendente = null;

    /// <summary>Ocioso conta da última atividade (renovação); máximo conta do início (visão §7.5).</summary>
    public bool Ativa(DateTimeOffset agora, TimeSpan ocioso, TimeSpan maximo) =>
        EncerradaEm is null && agora - UltimaAtividadeEm <= ocioso && agora - IniciadaEm <= maximo;

    public void RegistrarAtividade(DateTimeOffset agora) => UltimaAtividadeEm = agora;

    public void Encerrar(DateTimeOffset agora) => EncerradaEm ??= agora;
}

internal static class Texto
{
    internal static string? Cortar(string? valor, int maximo) =>
        string.IsNullOrEmpty(valor) ? null : valor.Length <= maximo ? valor : valor[..maximo];
}

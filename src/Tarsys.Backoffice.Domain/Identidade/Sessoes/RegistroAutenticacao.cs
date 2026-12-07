using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Identidade.Sessoes;

public enum EventoAutenticacao
{
    LoginSucesso,
    LoginFalha,
    CodigoEnviado,
    CodigoFalha,
    SenhaTrocada,
    SenhaRedefinida,
    ConviteAceito,
    SessaoRevogada,
    Saida,
    Bloqueio,
    TokenRenovacaoRecusada,
    SuporteAberto,
    SuporteEncerrado,
    SuporteEntrada,
    SuporteRecusado,
}

/// <summary>
/// O que aconteceu na autenticação, para investigação (visão §7.7, FR-027). Nunca guarda senha, código, token
/// nem o usuário digitado que não existe; o motivo é interno e não vai para a resposta.
/// </summary>
public sealed class RegistroAutenticacao : Entity
{
    private RegistroAutenticacao()
    {
    }

    public DateTimeOffset OcorreuEm { get; private set; }
    public EventoAutenticacao Evento { get; private set; }
    public string? Motivo { get; private set; }
    public Guid? EmpresaId { get; private set; }
    public Guid? AcessoId { get; private set; }
    public string? Ip { get; private set; }
    public string? Navegador { get; private set; }
    public string? CorrelationId { get; private set; }

    /// <summary>Sessão de suporte do evento (spec 006, research R7); nulo fora do modo suporte.</summary>
    public Guid? SessaoSuporteId { get; private set; }

    public static RegistroAutenticacao Registrar(EventoAutenticacao evento, string? motivo, Guid? empresaId, Guid? acessoId,
        string? ip, string? navegador, string? correlationId, DateTimeOffset agora, Guid? sessaoSuporteId = null) => new()
        {
            OcorreuEm = agora,
            Evento = evento,
            Motivo = Texto.Cortar(motivo, 40),
            EmpresaId = empresaId,
            AcessoId = acessoId,
            Ip = Texto.Cortar(ip, 45),
            Navegador = Texto.Cortar(navegador, 300),
            CorrelationId = Texto.Cortar(correlationId, 64),
            SessaoSuporteId = sessaoSuporteId,
        };
}

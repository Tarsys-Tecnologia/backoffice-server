namespace Tarsys.Backoffice.Infrastructure.Persistence.Comum;

/// <summary>Linha de <c>comum.Auditoria</c> (data-model.md). Só inserção.</summary>
public sealed class RegistroAuditoria
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTimeOffset OcorreuEm { get; set; }
    public Guid? EmpresaId { get; set; }
    public Guid? UsuarioId { get; set; }
    public string UsuarioNome { get; set; } = string.Empty;
    public string? Ator { get; set; }
    public string Entidade { get; set; } = string.Empty;
    public string EntidadeId { get; set; } = string.Empty;
    public string Acao { get; set; } = string.Empty;
    public string? Antes { get; set; }
    public string? Depois { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
}

/// <summary>Linha de <c>comum.OutboxMensagem</c> (data-model.md).</summary>
public sealed class OutboxMensagem
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Tipo { get; set; } = TiposOutbox.Webhook;
    public string Destino { get; set; } = string.Empty;
    public string? EventType { get; set; }
    public int? Versao { get; set; }
    public Guid? EmpresaId { get; set; }
    public string Conteudo { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CriadoEm { get; set; }
    public string Status { get; set; } = StatusOutbox.Pendente;
    public int Tentativas { get; set; }
    public DateTimeOffset ProximaTentativaEm { get; set; }
    public DateTimeOffset? BloqueadoAte { get; set; }
    public string? BloqueadoPor { get; set; }
    public DateTimeOffset? ProcessadoEm { get; set; }
    public string? UltimoErro { get; set; }
}

public static class TiposOutbox
{
    public const string Webhook = "Webhook";
    public const string Email = "Email";
}

public static class StatusOutbox
{
    public const string Pendente = "Pendente";
    public const string Entregue = "Entregue";
    public const string Falhou = "Falhou";
}

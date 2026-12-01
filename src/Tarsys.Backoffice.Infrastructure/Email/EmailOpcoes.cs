namespace Tarsys.Backoffice.Infrastructure.Email;

/// <summary>
/// Configuração de infraestrutura do e-mail (seção <c>Email</c>). Gmail e Brevo usam a mesma implementação SMTP,
/// mudando só host, porta, usuário e senha (FR-015). A senha vem de secret de ambiente / User Secrets.
/// </summary>
public sealed class EmailOpcoes
{
    /// <summary>Valor de <c>OutboxMensagem.Destino</c> para e-mails da fila.</summary>
    public string Destino { get; set; } = "SMTP";

    public SmtpOpcoes Smtp { get; set; } = new();

    public RemetenteEmail Remetente { get; set; } = new();

    public bool Configurado => !string.IsNullOrWhiteSpace(Smtp.Host) && !string.IsNullOrWhiteSpace(Remetente.Email);
}

public sealed class SmtpOpcoes
{
    public string Host { get; set; } = string.Empty;

    public int Porta { get; set; } = 587;

    public string? Usuario { get; set; }

    public string? Senha { get; set; }

    public SegurancaSmtp Seguranca { get; set; } = SegurancaSmtp.StartTls;
}

public enum SegurancaSmtp
{
    Nenhuma,
    StartTls,
    SslNaConexao,
}

public sealed class RemetenteEmail
{
    public string Email { get; set; } = string.Empty;

    public string? Nome { get; set; }
}

/// <summary>Cifra o conteúdo dos e-mails da fila (FR-016a). Implementada na API com ASP.NET Core Data Protection.</summary>
public interface ICifra
{
    string Proteger(string texto);

    string Desproteger(string textoCifrado);
}

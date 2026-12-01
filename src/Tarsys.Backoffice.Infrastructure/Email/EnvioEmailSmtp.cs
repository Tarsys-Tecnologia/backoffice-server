using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Infrastructure.Outbox;

namespace Tarsys.Backoffice.Infrastructure.Email;

/// <summary>Envio SMTP com MailKit (research R8). Nunca loga corpo, destinatário nem senha (FR-016, Art. XI).</summary>
public sealed partial class EnvioEmailSmtp(IOptions<EmailOpcoes> opcoes, ILogger<EnvioEmailSmtp> logger) : IEnvioEmail
{
    /// <summary>Código interno da falha de envio. Ganha HTTP e texto de tela na feature 003, quando houver endpoint.</summary>
    public const string CodigoFalha = "ENVIO_EMAIL_FALHOU";

    public async Task<Result<Unit>> EnviarAsync(MensagemEmail mensagem, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        try
        {
            await EnviarOuLancarAsync(mensagem, ct).ConfigureAwait(false);
            return Result<Unit>.Success(Unit.Value);
        }
        catch (Exception ex) when (EhFalhaDeEnvio(ex))
        {
            LogFalha(logger, mensagem.Categoria, ex.GetType().Name);
            return new Error(CodigoFalha, "Não foi possível enviar o e-mail agora.");
        }
    }

    /// <summary>Envia ou lança a exceção original (usado pelo worker para classificar o erro).</summary>
    internal async Task EnviarOuLancarAsync(MensagemEmail mensagem, CancellationToken ct)
    {
        var config = opcoes.Value;
        using var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(config.Remetente.Nome ?? string.Empty, config.Remetente.Email));
        foreach (var destinatario in mensagem.Para)
        {
            mime.To.Add(new MailboxAddress(destinatario.Nome ?? string.Empty, destinatario.Email));
        }

        mime.Subject = mensagem.Assunto;
        mime.Body = new BodyBuilder { HtmlBody = mensagem.Html, TextBody = mensagem.Texto }.ToMessageBody();

        using var cliente = new SmtpClient();
        cliente.Timeout = (int)TimeSpan.FromSeconds(10).TotalMilliseconds;
        var seguranca = config.Smtp.Seguranca switch
        {
            SegurancaSmtp.Nenhuma => SecureSocketOptions.None,
            SegurancaSmtp.SslNaConexao => SecureSocketOptions.SslOnConnect,
            _ => SecureSocketOptions.StartTls,
        };
        await cliente.ConnectAsync(config.Smtp.Host, config.Smtp.Porta, seguranca, ct).ConfigureAwait(false);
        if (config.Smtp.Usuario is { Length: > 0 } usuario && cliente.AuthenticationMechanisms.Count > 0)
        {
            await cliente.AuthenticateAsync(usuario, config.Smtp.Senha ?? string.Empty, ct).ConfigureAwait(false);
        }

        await cliente.SendAsync(mime, ct).ConfigureAwait(false);
        await cliente.DisconnectAsync(true, ct).ConfigureAwait(false);
        LogEnviado(logger, mensagem.Categoria, mensagem.Para.Count);
    }

    internal static bool EhFalhaDeEnvio(Exception ex) =>
        ex is SmtpCommandException or SmtpProtocolException or SocketException or AuthenticationException
            or ServiceNotConnectedException or IOException or TimeoutException;

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail {Categoria} enviado para {Quantidade} destinatário(s)")]
    private static partial void LogEnviado(ILogger logger, string categoria, int quantidade);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falha ao enviar e-mail {Categoria}: {TipoErro}")]
    private static partial void LogFalha(ILogger logger, string categoria, string tipoErro);
}

/// <summary>Classifica erro SMTP: 5xx é permanente (Falhou); 4xx e falha de conexão são temporários (repetir).</summary>
public static class ClassificadorSmtp
{
    public static DesfechoEntrega Classificar(Exception erro) => erro switch
    {
        SmtpCommandException comando when (int)comando.StatusCode >= 500 => DesfechoEntrega.Falhou,
        _ => DesfechoEntrega.Repetir,
    };
}

using System.Net.Sockets;
using AwesomeAssertions;
using MailKit.Net.Smtp;
using Tarsys.Backoffice.Infrastructure.Email;
using Tarsys.Backoffice.Infrastructure.Outbox;

namespace Tarsys.Backoffice.UnitTests.Infrastructure;

/// <summary>contracts/outbox-email.md: erro SMTP permanente (5xx) → Falhou direto; temporário (4xx, conexão) → repetir.</summary>
public sealed class ClassificadorSmtpTests
{
    [Fact]
    public void Classificar_Erro5xx_FalhaSemRepetir() =>
        ClassificadorSmtp.Classificar(new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxUnavailable, "550"))
            .Should().Be(DesfechoEntrega.Falhou);

    [Fact]
    public void Classificar_Erro4xx_Repetir() =>
        ClassificadorSmtp.Classificar(new SmtpCommandException(SmtpErrorCode.MessageNotAccepted, SmtpStatusCode.ServiceNotAvailable, "421"))
            .Should().Be(DesfechoEntrega.Repetir);

    [Fact]
    public void Classificar_FalhaDeConexao_Repetir() =>
        ClassificadorSmtp.Classificar(new SocketException((int)SocketError.ConnectionRefused))
            .Should().Be(DesfechoEntrega.Repetir);
}

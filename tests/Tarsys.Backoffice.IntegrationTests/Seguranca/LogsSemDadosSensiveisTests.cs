using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Seguranca;

/// <summary>SC-006, FR-016, FR-021: nenhum log tem corpo de e-mail, senha do SMTP ou segredo HMAC.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class LogsSemDadosSensiveisTests(BackofficeFactory factory)
{
    [Fact]
    public async Task Logs_DepoisDeEnviarEmailEEntregarWebhook_NaoTemCorpoSenhaNemSegredo()
    {
        var marcador = $"corpo-sigiloso-{Guid.NewGuid():N}";
        var assunto = $"sigilo-{Guid.NewGuid():N}";
        await using (var escopo = factory.Services.CreateAsyncScope())
        {
            var envio = escopo.ServiceProvider.GetRequiredService<IEnvioEmail>();
            (await envio.EnviarAsync(new MensagemEmail([new DestinatarioEmail("b@exemplo.test", null)], assunto, $"<p>{marcador}</p>", marcador, "Teste"),
                TestContext.Current.CancellationToken)).IsSuccess.Should().BeTrue();
        }

        var cliente = factory.CreateClient();
        await cliente.PostAsJsonAsync("/api/v1/exemplos", new { nome = "sigilo", destinoEvento = BackofficeFactory.DestinoTeste },
            TestContext.Current.CancellationToken);
        await factory.Mailpit.AguardarMensagemAsync(assunto, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken); // deixa o worker entregar o webhook

        var logs = factory.Logs.TextoCompleto();
        logs.Should().NotContain(marcador, "o corpo do e-mail nunca vai para o log");
        logs.Should().NotContain(BackofficeFactory.SenhaSmtpTeste, "a senha do SMTP nunca vai para o log");
        logs.Should().NotContain(BackofficeFactory.SegredoTeste, "o segredo HMAC nunca vai para o log");
    }
}

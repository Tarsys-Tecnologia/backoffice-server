using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Infrastructure.Email;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.Outbox;

namespace Tarsys.Backoffice.IntegrationTests.Email;

/// <summary>US4: e-mail imediato e pela fila (cenários US4-1, US4-2, US4-4; FR-014, FR-015, FR-016a).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class EmailTests(BackofficeFactory factory)
{
    private static MensagemEmail Mensagem(string assunto, string marcador) => new(
        [new DestinatarioEmail("ana@exemplo.test", "Ana")],
        assunto,
        $"<p>Seu código é <b>{marcador}</b></p>",
        $"Seu código é {marcador}",
        "CodigoEmail");

    [Fact]
    public async Task EnvioImediato_ChegaAoSmtpComRemetenteDestinatarioAssuntoECorpo()
    {
        var assunto = $"imediato-{Guid.NewGuid():N}";
        await using var escopo = factory.Services.CreateAsyncScope();
        var envio = escopo.ServiceProvider.GetRequiredService<IEnvioEmail>();

        var resultado = await envio.EnviarAsync(Mensagem(assunto, "483920"), TestContext.Current.CancellationToken);

        resultado.IsSuccess.Should().BeTrue();
        var mensagem = await factory.Mailpit.AguardarMensagemAsync(assunto, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        mensagem.Should().NotBeNull();
        mensagem!.Value.GetProperty("From").GetProperty("Address").GetString().Should().Be(BackofficeFactory.RemetenteTeste);
        mensagem.Value.GetProperty("To")[0].GetProperty("Address").GetString().Should().Be("ana@exemplo.test");
        mensagem.Value.GetProperty("Text").GetString().Should().Contain("483920");
    }

    [Fact]
    public async Task EnvioImediato_SmtpForaDoAr_DevolveErroSemExcecaoESemLogarConteudo()
    {
        var opcoes = Options.Create(new EmailOpcoes
        {
            Smtp = new SmtpOpcoes { Host = "127.0.0.1", Porta = 1, Seguranca = SegurancaSmtp.Nenhuma },
            Remetente = new RemetenteEmail { Email = BackofficeFactory.RemetenteTeste },
        });
        var envio = new EnvioEmailSmtp(opcoes, factory.Services.GetRequiredService<ILogger<EnvioEmailSmtp>>());
        var marcador = $"corpo-que-nao-pode-vazar-{Guid.NewGuid():N}";

        var resultado = await envio.EnviarAsync(Mensagem($"fora-{Guid.NewGuid():N}", marcador), TestContext.Current.CancellationToken);

        resultado.IsSuccess.Should().BeFalse();
        resultado.Error!.Code.Should().Be(EnvioEmailSmtp.CodigoFalha);
        factory.Logs.TextoCompleto().Should().NotContain(marcador);
    }

    [Fact]
    public async Task Fila_GravaCifradoNaOutbox_EWorkerEntregaPeloSmtp()
    {
        var assunto = $"fila-{Guid.NewGuid():N}";
        var marcador = $"link-unico-{Guid.NewGuid():N}";
        Guid id;
        await using (var escopo = factory.Services.CreateAsyncScope())
        {
            var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeTrabalho>();
            await unidade.IniciarAsync(TestContext.Current.CancellationToken);
            id = escopo.ServiceProvider.GetRequiredService<IFilaEmail>().Enfileirar(Mensagem(assunto, marcador));
            await unidade.ConfirmarAsync(TestContext.Current.CancellationToken);
        }

        var conteudo = await factory.ConsultarAsync<string>($"select \"Conteudo\" from comum.\"OutboxMensagem\" where \"Id\" = '{id}'");
        conteudo.Should().NotContain(marcador).And.NotContain(assunto).And.NotContain("ana@exemplo.test");

        var mensagem = await factory.Mailpit.AguardarMensagemAsync(assunto, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        mensagem.Should().NotBeNull("o worker entrega o e-mail da fila");
        mensagem!.Value.GetProperty("Text").GetString().Should().Contain(marcador);
        await AguardarStatusAsync(id, "Entregue");
    }

    [Fact]
    public async Task Fila_SmtpForaDoAr_RepeteDepois_ENaoPerdeOEmail()
    {
        var relogio = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var assunto = $"retry-email-{Guid.NewGuid():N}";
        var id = await OutboxApoio.InserirEmailAsync(factory, Mensagem(assunto, "x"), relogio.GetUtcNow(), destino: "SMTP-TESTE-RETRY");
        var fora = OutboxApoio.ProcessadorEmail(factory, "SMTP-TESTE-RETRY", "127.0.0.1", 1, relogio, "email-a");

        await fora.ProcessarLoteAsync(TestContext.Current.CancellationToken);

        var estado = await OutboxApoio.LerAsync(factory, id);
        estado.Status.Should().Be("Pendente");
        estado.Tentativas.Should().Be(1);

        relogio.Advance(TimeSpan.FromMinutes(1));
        var noAr = OutboxApoio.ProcessadorEmail(factory, "SMTP-TESTE-RETRY", factory.Mailpit.Host, factory.Mailpit.PortaSmtp, relogio, "email-b");
        await noAr.ProcessarLoteAsync(TestContext.Current.CancellationToken);

        (await OutboxApoio.LerAsync(factory, id)).Status.Should().Be("Entregue");
        (await factory.Mailpit.AguardarMensagemAsync(assunto, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Should().NotBeNull();
    }

    private async Task AguardarStatusAsync(Guid id, string status)
    {
        var fim = DateTimeOffset.UtcNow.AddSeconds(10);
        while (DateTimeOffset.UtcNow < fim && (await OutboxApoio.LerAsync(factory, id)).Status != status)
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }

        (await OutboxApoio.LerAsync(factory, id)).Status.Should().Be(status);
    }
}

using System.Text.Json;
using Microsoft.Extensions.Options;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Infrastructure.Outbox;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Comum;

namespace Tarsys.Backoffice.Infrastructure.Email;

/// <summary>
/// Grava o e-mail na outbox (<c>Tipo = Email</c>), com o conteúdo cifrado (FR-016a, contracts/outbox-email.md).
/// </summary>
public sealed class FilaEmail(ComumDbContext contexto, ICifra cifra, ICorrelacao correlacao, TimeProvider relogio,
    IOptions<EmailOpcoes> opcoes) : IFilaEmail
{
    public Guid Enfileirar(MensagemEmail mensagem)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        var agora = relogio.GetUtcNow();
        var registro = new OutboxMensagem
        {
            Id = Guid.CreateVersion7(),
            Tipo = TiposOutbox.Email,
            Destino = opcoes.Value.Destino,
            Conteudo = cifra.Proteger(JsonSerializer.Serialize(mensagem)),
            CorrelationId = correlacao.Id,
            CriadoEm = agora,
            Status = StatusOutbox.Pendente,
            ProximaTentativaEm = agora,
        };
        contexto.Outbox.Add(registro);
        return registro.Id;
    }
}

/// <summary>Entrega de e-mail da fila pelo worker: decifra, envia e classifica o erro (research R8).</summary>
public sealed class EntregadorEmail(EnvioEmailSmtp envio, ICifra cifra, IOptions<EmailOpcoes> opcoes)
{
    public string Destino => opcoes.Value.Destino;

    public bool Configurado => opcoes.Value.Configurado;

    public async Task<(DesfechoEntrega Desfecho, string? Erro, string Categoria)> EntregarAsync(OutboxMensagem registro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(registro);
        var mensagem = JsonSerializer.Deserialize<MensagemEmail>(cifra.Desproteger(registro.Conteudo))
            ?? throw new InvalidOperationException($"E-mail {registro.Id} da fila está vazio.");
        try
        {
            await envio.EnviarOuLancarAsync(mensagem, ct).ConfigureAwait(false);
            return (DesfechoEntrega.Entregue, null, mensagem.Categoria);
        }
        catch (Exception ex) when (EnvioEmailSmtp.EhFalhaDeEnvio(ex))
        {
            var erro = ex is MailKit.Net.Smtp.SmtpCommandException comando ? $"SMTP {(int)comando.StatusCode}" : ex.GetType().Name;
            return (ClassificadorSmtp.Classificar(ex), erro, mensagem.Categoria);
        }
    }
}

using System.Globalization;
using System.Net;
using System.Text;
using Tarsys.Backoffice.Infrastructure.Persistence.Comum;

namespace Tarsys.Backoffice.Infrastructure.Outbox;

/// <summary>
/// Faz o POST do evento com os headers do transporte do CRM. O <see cref="HttpClient"/> é registrado pela API
/// (cliente tipado, timeout de 10 s).
/// </summary>
public sealed class EntregadorWebhook(HttpClient http)
{
    /// <returns>Status da resposta, ou <c>null</c> em timeout/erro de rede.</returns>
    public async Task<HttpStatusCode?> EntregarAsync(DestinoWebhook destino, OutboxMensagem mensagem, long timestamp, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(destino);
        ArgumentNullException.ThrowIfNull(mensagem);
        using var pedido = new HttpRequestMessage(HttpMethod.Post, destino.Url)
        {
            Content = new StringContent(mensagem.Conteudo, Encoding.UTF8, "application/json"),
        };
        pedido.Headers.Add("X-Tarsys-Event-Id", mensagem.Id.ToString());
        pedido.Headers.Add("X-Tarsys-Event-Type", mensagem.EventType);
        pedido.Headers.Add("X-Tarsys-Timestamp", timestamp.ToString(CultureInfo.InvariantCulture));
        pedido.Headers.Add("X-Tarsys-Signature", AssinaturaWebhook.Assinar(destino.Segredo, timestamp, mensagem.Conteudo));
        pedido.Headers.Add("X-Correlation-Id", mensagem.CorrelationId);

        try
        {
            using var resposta = await http.SendAsync(pedido, ct).ConfigureAwait(false);
            return resposta.StatusCode;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return null; // timeout de 10 s
        }
    }
}

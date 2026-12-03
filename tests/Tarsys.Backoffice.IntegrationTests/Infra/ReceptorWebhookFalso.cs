using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using Tarsys.Backoffice.Infrastructure.Outbox;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>Uma requisição de webhook recebida pelo receptor de teste.</summary>
public sealed record WebhookRecebido(Uri Url, IReadOnlyDictionary<string, string> Headers, string Corpo, DateTimeOffset RecebidoEm)
{
    /// <summary>Confere a assinatura como o receptor do CRM: HMAC do timestamp + corpo bruto com o segredo do destino.</summary>
    public bool AssinaturaValida(string segredo) =>
        Headers.TryGetValue("X-Tarsys-Timestamp", out var timestamp) && Headers.TryGetValue("X-Tarsys-Signature", out var assinatura)
        && AssinaturaWebhook.Validar(segredo, long.Parse(timestamp, CultureInfo.InvariantCulture), Corpo, assinatura);
}

/// <summary>
/// Receptor de webhook em memória (substitui a rede no HttpClient do entregador). Guarda o que recebeu e
/// responde o status configurado por host, para simular o CRM/Bot no ar, fora do ar ou recusando.
/// </summary>
public sealed class ReceptorWebhookFalso : HttpMessageHandler
{
    private readonly ConcurrentQueue<WebhookRecebido> _recebidos = new();
    private readonly ConcurrentDictionary<string, Func<HttpStatusCode?>> _respostas = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<WebhookRecebido> Recebidos => [.. _recebidos];

    /// <summary>Espera (até 15 s) chegar um webhook que satisfaça o filtro; falha o teste se não chegar.</summary>
    public async Task<WebhookRecebido> EsperarAsync(Func<WebhookRecebido, bool> filtro, CancellationToken ct)
    {
        var limite = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < limite)
        {
            if (_recebidos.FirstOrDefault(filtro) is { } recebido)
            {
                return recebido;
            }

            await Task.Delay(100, ct);
        }

        throw new TimeoutException("O webhook esperado não chegou ao receptor em 15 s.");
    }

    /// <summary>Define a resposta para um host. <c>null</c> simula timeout/erro de rede.</summary>
    public void Responder(string host, Func<HttpStatusCode?> resposta) => _respostas[host] = resposta;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var corpo = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
            .ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        _recebidos.Enqueue(new WebhookRecebido(request.RequestUri!, headers, corpo, DateTimeOffset.UtcNow));

        var status = _respostas.TryGetValue(request.RequestUri!.Host, out var resposta) ? resposta() : HttpStatusCode.OK;
        if (status is null)
        {
            throw new HttpRequestException("Receptor fora do ar (simulado).");
        }

        return new HttpResponseMessage(status.Value);
    }
}

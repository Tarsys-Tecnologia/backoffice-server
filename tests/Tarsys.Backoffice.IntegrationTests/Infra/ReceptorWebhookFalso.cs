using System.Collections.Concurrent;
using System.Net;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>Uma requisição de webhook recebida pelo receptor de teste.</summary>
public sealed record WebhookRecebido(Uri Url, IReadOnlyDictionary<string, string> Headers, string Corpo, DateTimeOffset RecebidoEm);

/// <summary>
/// Receptor de webhook em memória (substitui a rede no HttpClient do entregador). Guarda o que recebeu e
/// responde o status configurado por host, para simular o CRM/Bot no ar, fora do ar ou recusando.
/// </summary>
public sealed class ReceptorWebhookFalso : HttpMessageHandler
{
    private readonly ConcurrentQueue<WebhookRecebido> _recebidos = new();
    private readonly ConcurrentDictionary<string, Func<HttpStatusCode?>> _respostas = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<WebhookRecebido> Recebidos => [.. _recebidos];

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

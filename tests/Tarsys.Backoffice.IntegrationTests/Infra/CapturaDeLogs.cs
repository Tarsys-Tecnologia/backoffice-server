using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>Sink do Serilog que guarda os eventos em memória, para os testes conferirem o que foi logado.</summary>
public sealed class CapturaDeLogs : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _eventos = new();

    public IReadOnlyCollection<LogEvent> Eventos => [.. _eventos];

    public void Emit(LogEvent logEvent) => _eventos.Enqueue(logEvent);

    public IEnumerable<LogEvent> ComCorrelacao(string correlationId) =>
        Eventos.Where(e => e.Properties.TryGetValue("CorrelationId", out var valor)
                           && valor is ScalarValue { Value: string s } && s == correlationId);

    /// <summary>Todo o texto logado (mensagens, propriedades e exceções), para procurar dados sensíveis.</summary>
    public string TextoCompleto() => string.Join('\n', Eventos.Select(e =>
        $"{e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture)} {string.Join(' ', e.Properties.Select(p => $"{p.Key}={p.Value}"))} {e.Exception}"));
}

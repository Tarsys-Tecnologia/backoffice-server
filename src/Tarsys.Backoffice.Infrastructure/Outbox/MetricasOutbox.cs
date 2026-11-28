using System.Diagnostics.Metrics;

namespace Tarsys.Backoffice.Infrastructure.Outbox;

/// <summary>Métricas da outbox no meter <c>Tarsys.Backoffice</c> (FR-011a). Exportadas por OpenTelemetry quando configurado.</summary>
public sealed class MetricasOutbox : IDisposable
{
    public const string NomeMeter = "Tarsys.Backoffice";
    public const string NomeFalhou = "backoffice.outbox.falhou";

    private readonly Meter _meter = new(NomeMeter);
    private readonly Counter<long> _falhou;

    public MetricasOutbox() =>
        _falhou = _meter.CreateCounter<long>(NomeFalhou, unit: "{evento}",
            description: "Eventos e e-mails da outbox que viraram Falhou (precisam de reenvio manual).");

    public void RegistrarFalha(string tipo, string destino) =>
        _falhou.Add(1, new KeyValuePair<string, object?>("tipo", tipo), new KeyValuePair<string, object?>("destino", destino));

    public void Dispose() => _meter.Dispose();
}

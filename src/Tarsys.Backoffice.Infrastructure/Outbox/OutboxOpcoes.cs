namespace Tarsys.Backoffice.Infrastructure.Outbox;

/// <summary>Configuração de infraestrutura da outbox (seção <c>Outbox</c>). Nada de regra por empresa (Art. IV).</summary>
public sealed class OutboxOpcoes
{
    public int IntervaloSegundos { get; set; } = 5;

    public int TamanhoLote { get; set; } = 20;

    public int ReservaSegundos { get; set; } = 60;

    public int RetencaoEntreguesDias { get; set; } = 30;

    /// <summary>Destino por produto (ex.: <c>CRM</c>, <c>TARSYSBOT</c>). Os segredos vêm de secret de ambiente (FR-013).</summary>
    public Dictionary<string, DestinoWebhook> Destinos { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class DestinoWebhook
{
    public Uri? Url { get; set; }

    public string Segredo { get; set; } = string.Empty;

    /// <summary>Segredo anterior, aceito pelo receptor durante a rotação. O Backoffice assina sempre com o atual.</summary>
    public string? SegredoAnterior { get; set; }

    public bool Configurado => Url is not null && !string.IsNullOrWhiteSpace(Segredo);
}

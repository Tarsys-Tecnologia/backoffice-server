using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Comum;

namespace Tarsys.Backoffice.Infrastructure.Outbox;

/// <summary>
/// Grava o evento em <c>comum.OutboxMensagem</c> pelo <see cref="ComumDbContext"/>, que está na mesma transação
/// do command (FR-010). O corpo segue o envelope do CRM, com os dados no mesmo nível. Cada evento gravado vai para o
/// log com tipo, destino e empresa, nunca o corpo (spec 004, Art. X).
/// </summary>
public sealed partial class OutboxWriter(ComumDbContext contexto, ICorrelacao correlacao, TimeProvider relogio, ILogger<OutboxWriter> log) : IOutbox
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public Guid Gravar(EventoIntegracao evento)
    {
        ArgumentNullException.ThrowIfNull(evento);
        var agora = relogio.GetUtcNow();
        var id = Guid.CreateVersion7();

        var corpo = new JsonObject
        {
            ["eventId"] = id,
            ["eventType"] = evento.EventType,
            ["version"] = evento.Versao,
            ["occurredAt"] = agora,
            ["tenantId"] = evento.EmpresaId,
            ["correlationId"] = correlacao.Id,
        };
        if (JsonSerializer.SerializeToNode(evento.Dados, _json) is JsonObject dados)
        {
            foreach (var (chave, valor) in dados)
            {
                corpo[chave] = valor?.DeepClone();
            }
        }

        contexto.Outbox.Add(new OutboxMensagem
        {
            Id = id,
            Tipo = TiposOutbox.Webhook,
            Destino = evento.Destino,
            EventType = evento.EventType,
            Versao = evento.Versao,
            EmpresaId = evento.EmpresaId,
            Conteudo = corpo.ToJsonString(),
            CorrelationId = correlacao.Id,
            CriadoEm = agora,
            Status = StatusOutbox.Pendente,
            ProximaTentativaEm = agora,
        });
        EventoGravado(log, id, evento.EventType, evento.Versao, evento.Destino, evento.EmpresaId);
        return id;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox: {EventId} {EventType} v{Versao} para {Destino}, empresa {EmpresaId}")]
    private static partial void EventoGravado(ILogger logger, Guid eventId, string eventType, int versao, string destino, Guid? empresaId);
}

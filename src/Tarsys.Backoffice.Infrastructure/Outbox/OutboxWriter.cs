using System.Text.Json;
using System.Text.Json.Nodes;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Comum;

namespace Tarsys.Backoffice.Infrastructure.Outbox;

/// <summary>
/// Grava o evento em <c>comum.OutboxMensagem</c> pelo <see cref="ComumDbContext"/>, que está na mesma transação
/// do command (FR-010). O corpo segue o envelope do CRM, com os dados no mesmo nível.
/// </summary>
public sealed class OutboxWriter(ComumDbContext contexto, ICorrelacao correlacao, TimeProvider relogio) : IOutbox
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public void Gravar(EventoIntegracao evento)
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
    }
}

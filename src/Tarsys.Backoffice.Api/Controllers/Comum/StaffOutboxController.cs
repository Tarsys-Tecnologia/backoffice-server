using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Outbox;

namespace Tarsys.Backoffice.Api.Controllers.Comum;

/// <summary>Entregas com falha: eventos e e-mails que esgotaram as tentativas (spec 004, US6; staff-produtos-api).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/outbox")]
public sealed class StaffOutboxController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet("falhas")]
    public async Task<IActionResult> ListarFalhas([FromQuery] string? destino, [FromQuery] string? tipo, [FromQuery] Guid? empresaId,
        [FromQuery] int pagina = 1, [FromQuery] int tamanhoPagina = 20, CancellationToken ct = default) =>
        this.ToHttp(await dispatcher.Query(new ListarFalhasOutboxQuery(destino, tipo, empresaId, pagina, tamanhoPagina), ct));

    [HttpPost("{id:guid}/reenviar")]
    public async Task<IActionResult> Reenviar(Guid id, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new ReenviarOutboxCommand(id), ct));

    [HttpPost("reenviar")]
    public async Task<IActionResult> ReenviarDestino(ReenviarDestinoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Send(new ReenviarOutboxDestinoCommand(request.Destino ?? string.Empty), ct);
        return resultado.IsSuccess ? Ok(new QuantidadeReenviada(resultado.Value)) : this.ToHttp(resultado);
    }
}

public sealed record ReenviarDestinoRequest(string? Destino);

public sealed record QuantidadeReenviada(int Quantidade);

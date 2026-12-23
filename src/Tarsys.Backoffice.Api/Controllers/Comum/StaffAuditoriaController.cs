using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Comum.Auditoria;

namespace Tarsys.Backoffice.Api.Controllers.Comum;

/// <summary>Consulta de auditoria pelo staff, só leitura (spec 009).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/auditoria")]
public sealed class StaffAuditoriaController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] Guid? empresaId, [FromQuery] string? entidade, [FromQuery] string? entidadeId,
        [FromQuery] Guid? usuarioId, [FromQuery] DateTimeOffset? de, [FromQuery] DateTimeOffset? ate, [FromQuery] int pagina = 1,
        [FromQuery] int tamanho = 50, CancellationToken ct = default) =>
        this.ToHttp(await dispatcher.Query(new ListarAuditoriaQuery(empresaId, entidade, entidadeId, usuarioId, de, ate, pagina, tamanho), ct));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ObterAuditoriaQuery(id), ct));
}

using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Integracao;

namespace Tarsys.Backoffice.Api.Controllers.Identidade;

/// <summary>Credenciais de integração das empresas, mantidas pelo staff (spec 009; docs/contratos/credenciais-integracao-api.openapi.yaml).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/empresas/{empresaId:guid}/credenciais-integracao")]
public sealed class StaffCredenciaisIntegracaoController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(Guid empresaId, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ListarCredenciaisIntegracaoQuery(empresaId), ct));

    [HttpPost]
    public async Task<IActionResult> Criar(Guid empresaId, CriarCredencialIntegracaoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        // O segredo aparece uma vez: nada de cache.
        Response.Headers.CacheControl = "no-store";
        var resultado = await dispatcher.Send(new CriarCredencialIntegracaoCommand(empresaId, request.Produto ?? string.Empty,
            request.Descricao ?? string.Empty), ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/empresas/{empresaId}/credenciais-integracao/{resultado.Value.Id}", resultado.Value)
            : this.ToHttp(resultado);
    }

    [HttpPost("{id:guid}/revogar")]
    public async Task<IActionResult> Revogar(Guid empresaId, Guid id, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new RevogarCredencialIntegracaoCommand(empresaId, id), ct));

    [HttpPost("{id:guid}/trocar-segredo")]
    public async Task<IActionResult> TrocarSegredo(Guid empresaId, Guid id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return this.ToHttp(await dispatcher.Send(new TrocarSegredoCredencialCommand(empresaId, id), ct));
    }
}

public sealed record CriarCredencialIntegracaoRequest(string? Produto, string? Descricao);

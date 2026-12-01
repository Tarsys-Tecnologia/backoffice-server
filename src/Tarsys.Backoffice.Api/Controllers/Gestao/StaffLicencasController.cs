using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Licencas;

namespace Tarsys.Backoffice.Api.Controllers.Gestao;

/// <summary>Licenças das empresas por produto (spec 002, US2; contrato em staff-api.openapi.yaml).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1")]
public sealed class StaffLicencasController(IDispatcher dispatcher) : ControllerBase
{
    [HttpPost("empresas/{id:guid}/licencas")]
    public async Task<IActionResult> Registrar(Guid id, RegistrarLicencaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Send(new RegistrarLicencaCommand(id, request.Produto ?? string.Empty,
            request.Plano ?? string.Empty, request.Status ?? string.Empty, request.ValidaDe, request.ValidaAte), ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/licencas/{resultado.Value}", new IdCriado(resultado.Value))
            : this.ToHttp(resultado);
    }

    [HttpPut("licencas/{id:guid}")]
    public async Task<IActionResult> Editar(Guid id, EditarLicencaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(
            new EditarLicencaCommand(id, request.Plano ?? string.Empty, request.ValidaAte, request.Versao ?? string.Empty), ct));
    }

    [HttpPost("licencas/{id:guid}/{acao}")]
    public async Task<IActionResult> MudarStatus(Guid id, string acao, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new MudarStatusLicencaCommand(id, acao), ct));
}

public sealed record RegistrarLicencaRequest(string? Produto, string? Plano, string? Status, DateTimeOffset ValidaDe, DateTimeOffset? ValidaAte);

public sealed record EditarLicencaRequest(string? Plano, DateTimeOffset? ValidaAte, string? Versao);

using Microsoft.AspNetCore.Mvc;
using OpenIddict.Abstractions;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Suporte;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Api.Controllers.Identidade;

/// <summary>
/// Sessões de suporte do staff (spec 006; <c>contracts/suporte-api.openapi.yaml</c>). Só o token do painel identifica o staff
/// para o <c>act</c>: a chave <c>X-Chave-Staff</c> passa na política, mas aqui recebe 403 (FR-007).
/// </summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/suporte/sessoes")]
public sealed class StaffSuporteController(IDispatcher dispatcher) : ControllerBase
{
    private Guid? Staff => Guid.TryParse(User.FindFirst(OpenIddictConstants.Claims.Subject)?.Value, out var id) ? id : null;

    private IActionResult SemStaff() =>
        this.ToHttp(Result<Unit>.Failure(new Error(Error.Codigos.Proibido, "Sessão de suporte exige o login do staff no painel (sem a chave provisória).")));

    [HttpPost]
    public async Task<IActionResult> Abrir(AbrirSessaoSuporteRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Staff is not { } staff)
        {
            return SemStaff();
        }

        var resultado = await dispatcher.Send(new AbrirSessaoSuporteCommand(staff, request.EmpresaId ?? Guid.Empty, request.Produto ?? string.Empty,
            request.Motivo ?? string.Empty), ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/suporte/sessoes/{resultado.Value.Id}", resultado.Value)
            : this.ToHttp(resultado);
    }

    [HttpPost("{id:guid}/encerrar")]
    public async Task<IActionResult> Encerrar(Guid id, CancellationToken ct) =>
        Staff is { } staff ? this.ToNoContent(await dispatcher.Send(new EncerrarSessaoSuporteCommand(staff, id), ct)) : SemStaff();
}

public sealed record AbrirSessaoSuporteRequest(Guid? EmpresaId, string? Produto, string? Motivo);

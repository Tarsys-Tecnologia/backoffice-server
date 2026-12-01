using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Consultas;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.CriarEmpresa;

namespace Tarsys.Backoffice.Api.Controllers.Gestao;

/// <summary>Empresas clientes, operadas pelo staff da Tarsys (spec 002; contrato em staff-api.openapi.yaml).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/empresas")]
public sealed class StaffEmpresasController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] string? busca, [FromQuery] string? status,
        [FromQuery] int pagina = 1, [FromQuery] int tamanhoPagina = 20, CancellationToken ct = default) =>
        this.ToHttp(await dispatcher.Query(new ListarEmpresasQuery(busca, status, pagina, tamanhoPagina), ct));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ObterEmpresaQuery(id), ct));

    [HttpPost]
    public async Task<IActionResult> Criar(CriarEmpresaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = new CriarEmpresaCommand(
            request.Codigo ?? string.Empty,
            request.Nome ?? string.Empty,
            request.NomeFantasia,
            request.Documento,
            request.Contato,
            request.FusoHorario,
            request.Segmento,
            request.Unidades?.Select(u => u.Nome ?? string.Empty).ToList() ?? []);
        var resultado = await dispatcher.Send(command, ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/empresas/{resultado.Value}", new IdCriado(resultado.Value))
            : this.ToHttp(resultado);
    }
}

public sealed record NomeUnidadeRequest(string? Nome);

public sealed record CriarEmpresaRequest(
    string? Codigo,
    string? Nome,
    string? NomeFantasia,
    string? Documento,
    ContatoDto? Contato,
    string? FusoHorario,
    string? Segmento,
    IReadOnlyList<NomeUnidadeRequest>? Unidades);

public sealed record IdCriado(Guid Id);

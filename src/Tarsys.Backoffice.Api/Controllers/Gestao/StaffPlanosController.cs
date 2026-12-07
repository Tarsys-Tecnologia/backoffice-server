using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Planos;

namespace Tarsys.Backoffice.Api.Controllers.Gestao;

/// <summary>Catálogo de planos e módulos dos produtos (spec 007, US1; contrato em planos-parametros-api.openapi.yaml).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1")]
public sealed class StaffPlanosController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet("produtos/{produto}/modulos")]
    public async Task<IActionResult> Modulos(string produto, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ListarModulosQuery(produto), ct));

    [HttpGet("planos")]
    public async Task<IActionResult> Listar([FromQuery] string? produto, [FromQuery] string? situacao, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ListarPlanosQuery(produto, situacao), ct));

    [HttpGet("planos/{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ObterPlanoQuery(id), ct));

    [HttpPost("planos")]
    public async Task<IActionResult> Criar(CriarPlanoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Send(new CriarPlanoCommand(request.Produto ?? string.Empty, request.Codigo ?? string.Empty,
            request.Nome ?? string.Empty, request.Descricao, request.Modulos ?? [], request.Limites), ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/planos/{resultado.Value}", new IdCriado(resultado.Value))
            : this.ToHttp(resultado);
    }

    [HttpPut("planos/{id:guid}")]
    public async Task<IActionResult> Editar(Guid id, EditarPlanoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new EditarPlanoCommand(id, request.Nome ?? string.Empty, request.Descricao,
            request.Modulos ?? [], request.Limites, request.Versao ?? string.Empty), ct));
    }

    [HttpPost("planos/{id:guid}/{acao:regex(^(arquivar|reativar)$)}")]
    public async Task<IActionResult> MudarSituacao(Guid id, string acao, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new MudarSituacaoPlanoCommand(id, acao), ct));
}

public sealed record CriarPlanoRequest(string? Produto, string? Codigo, string? Nome, string? Descricao, IReadOnlyList<string>? Modulos,
    IReadOnlyDictionary<string, int>? Limites);

public sealed record EditarPlanoRequest(string? Nome, string? Descricao, IReadOnlyList<string>? Modulos, IReadOnlyDictionary<string, int>? Limites,
    string? Versao);

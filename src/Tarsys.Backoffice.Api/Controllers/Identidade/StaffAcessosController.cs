using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;

namespace Tarsys.Backoffice.Api.Controllers.Identidade;

/// <summary>Acessos das empresas mantidos pelo staff (spec 003, FR-030, FR-031a; contracts/staff-acessos-api.openapi.yaml).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/empresas/{empresaId:guid}/acessos")]
public sealed class StaffAcessosController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(Guid empresaId, [FromQuery] string? situacao, [FromQuery] string? busca, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ListarAcessosQuery(empresaId, situacao, busca), ct));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid empresaId, Guid id, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ObterAcessoQuery(empresaId, id, Solicitante.Staff), ct));

    [HttpPost]
    public async Task<IActionResult> Criar(Guid empresaId, CriarAcessoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Send(new CriarAcessoCommand(empresaId, request.Nome ?? string.Empty, request.Usuario ?? string.Empty,
            request.Email, request.Cargo ?? string.Empty, request.Unidades ?? [], request.Produtos ?? [], request.DoisFatores, Solicitante.Staff), ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/empresas/{empresaId}/acessos/{resultado.Value.Id}", resultado.Value)
            : this.ToHttp(resultado);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Editar(Guid empresaId, Guid id, EditarAcessoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new EditarAcessoCommand(empresaId, id,
            new DadosPessoaAcesso(request.Nome ?? string.Empty, request.Email, request.DoisFatores), request.Cargo ?? string.Empty,
            request.Unidades ?? [], request.Produtos ?? [], request.Versao ?? string.Empty, Solicitante.Staff), ct));
    }

    [HttpPost("{id:guid}/{acao:regex(^(desativar|reativar)$)}")]
    public async Task<IActionResult> MudarSituacao(Guid empresaId, Guid id, string acao, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new MudarSituacaoAcessoCommand(empresaId, id, acao, Solicitante.Staff), ct));

    [HttpPost("{id:guid}/reenviar-convite")]
    public async Task<IActionResult> ReenviarConvite(Guid empresaId, Guid id, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new ReenviarConviteCommand(empresaId, id, Solicitante.Staff), ct));

    [HttpPost("{id:guid}/senha-provisoria")]
    public async Task<IActionResult> SenhaProvisoria(Guid empresaId, Guid id, CancellationToken ct)
    {
        // A senha aparece uma vez: nada de cache (fluxo 05).
        Response.Headers.CacheControl = "no-store";
        return this.ToHttp(await dispatcher.Send(new GerarSenhaProvisoriaCommand(empresaId, id, Solicitante.Staff), ct));
    }
}

public sealed record CriarAcessoRequest(string? Nome, string? Usuario, string? Email, string? Cargo, IReadOnlyList<Guid>? Unidades,
    IReadOnlyList<string>? Produtos, bool DoisFatores);

public sealed record EditarAcessoRequest(string? Nome, string? Email, string? Cargo, IReadOnlyList<Guid>? Unidades, IReadOnlyList<string>? Produtos,
    bool DoisFatores, string? Versao);

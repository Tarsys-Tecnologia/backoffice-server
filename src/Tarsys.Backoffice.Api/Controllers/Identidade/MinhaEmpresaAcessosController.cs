using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;

namespace Tarsys.Backoffice.Api.Controllers.Identidade;

/// <summary>
/// Acessos da própria empresa, pelo Administrador e pelo Gerente (spec 005; contracts/minha-empresa-api.openapi.yaml;
/// fluxo docs/front/09). A empresa e quem pede vêm sempre do token; os casos de uso são os do staff, com o ator.
/// </summary>
[ApiController]
[Authorize(Policy = MinhaEmpresa.Politica)]
[Route("api/v1/acessos")]
public sealed class MinhaEmpresaAcessosController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] string? situacao, [FromQuery] Guid? unidadeId, [FromQuery] string? busca,
        CancellationToken ct, [FromQuery] int pagina = 1, [FromQuery] int tamanhoPagina = 50)
    {
        var (empresaId, solicitante) = MinhaEmpresa.QuemPede(User);
        return this.ToHttp(await dispatcher.Query(
            new ListarPaginaAcessosQuery(empresaId, solicitante, situacao, unidadeId, busca, pagina, tamanhoPagina), ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        var (empresaId, solicitante) = MinhaEmpresa.QuemPede(User);
        return this.ToHttp(await dispatcher.Query(new ObterAcessoQuery(empresaId, id, solicitante), ct));
    }

    [HttpPost]
    public async Task<IActionResult> Criar(CriarAcessoMinhaEmpresaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (empresaId, solicitante) = MinhaEmpresa.QuemPede(User);
        var resultado = await dispatcher.Send(new CriarAcessoCommand(empresaId, request.Nome ?? string.Empty, request.Usuario ?? string.Empty,
            request.Email, request.Cargo ?? string.Empty, request.Unidades ?? [], request.Produtos ?? [], DoisFatores: false, solicitante), ct);
        return resultado.IsSuccess ? Created($"/api/v1/acessos/{resultado.Value.Id}", resultado.Value) : this.ToHttp(resultado);
    }

    /// <summary>Altera cargo, unidades e produtos; nome, e-mail e código do e-mail ficam como estão (research R5).</summary>
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Editar(Guid id, EditarAcessoMinhaEmpresaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (empresaId, solicitante) = MinhaEmpresa.QuemPede(User);
        return this.ToNoContent(await dispatcher.Send(new EditarAcessoCommand(empresaId, id, Pessoa: null, request.Cargo ?? string.Empty,
            request.Unidades ?? [], request.Produtos ?? [], request.Versao ?? string.Empty, solicitante), ct));
    }

    [HttpPost("{id:guid}/{acao:regex(^(desativar|reativar)$)}")]
    public async Task<IActionResult> MudarSituacao(Guid id, string acao, CancellationToken ct)
    {
        var (empresaId, solicitante) = MinhaEmpresa.QuemPede(User);
        return this.ToNoContent(await dispatcher.Send(new MudarSituacaoAcessoCommand(empresaId, id, acao, solicitante), ct));
    }

    [HttpPost("{id:guid}/reenviar-convite")]
    public async Task<IActionResult> ReenviarConvite(Guid id, CancellationToken ct)
    {
        var (empresaId, solicitante) = MinhaEmpresa.QuemPede(User);
        return this.ToNoContent(await dispatcher.Send(new ReenviarConviteCommand(empresaId, id, solicitante), ct));
    }

    [HttpPost("{id:guid}/senha-provisoria")]
    public async Task<IActionResult> SenhaProvisoria(Guid id, CancellationToken ct)
    {
        // A senha aparece uma vez: nada de cache (fluxo 05).
        Response.Headers.CacheControl = "no-store";
        var (empresaId, solicitante) = MinhaEmpresa.QuemPede(User);
        return this.ToHttp(await dispatcher.Send(new GerarSenhaProvisoriaCommand(empresaId, id, solicitante), ct));
    }
}

public sealed record CriarAcessoMinhaEmpresaRequest(string? Nome, string? Usuario, string? Email, string? Cargo, IReadOnlyList<Guid>? Unidades,
    IReadOnlyList<string>? Produtos);

public sealed record EditarAcessoMinhaEmpresaRequest(string? Cargo, IReadOnlyList<Guid>? Unidades, IReadOnlyList<string>? Produtos, string? Versao);

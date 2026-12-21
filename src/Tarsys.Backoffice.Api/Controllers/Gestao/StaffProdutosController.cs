using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Produtos;

namespace Tarsys.Backoffice.Api.Controllers.Gestao;

/// <summary>Catálogo de produtos da Tarsys (spec 002, US4; cadastro em docs/contratos/produtos-api.openapi.yaml). Os módulos do produto ficam em <c>StaffPlanosController</c>.</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/produtos")]
public sealed class StaffProdutosController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct) => this.ToHttp(await dispatcher.Query(new ListarProdutosQuery(), ct));

    [HttpPost]
    public async Task<IActionResult> Criar(CriarProdutoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Send(new CriarProdutoCommand(request.Codigo ?? string.Empty, request.Nome ?? string.Empty,
            request.PrefixoModulo ?? string.Empty), ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/produtos/{resultado.Value}", new CodigoCriado(resultado.Value))
            : this.ToHttp(resultado);
    }

    [HttpPatch("{codigo}")]
    public async Task<IActionResult> Renomear(string codigo, RenomearProdutoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new RenomearProdutoCommand(codigo, request.Nome ?? string.Empty), ct));
    }
}

public sealed record CriarProdutoRequest(string? Codigo, string? Nome, string? PrefixoModulo);

public sealed record RenomearProdutoRequest(string? Nome);

public sealed record CodigoCriado(string Codigo);

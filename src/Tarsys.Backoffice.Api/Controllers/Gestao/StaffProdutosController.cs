using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Produtos;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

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

    [HttpPut("{codigo}/sessao")]
    public async Task<IActionResult> DefinirSessao(string codigo, DefinirSessaoProdutoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var perfil = new PerfilSessao(request.TokenAcessoMinutos, request.ColaboradorOciosoMinutos, request.ColaboradorMaximoHoras,
            request.PrivilegiadaOciosoMinutos, request.PrivilegiadaMaximoHoras);
        return this.ToNoContent(await dispatcher.Send(new DefinirSessaoProdutoCommand(codigo, perfil), ct));
    }

    [HttpPost("{produto}/modulos")]
    public async Task<IActionResult> CriarModulo(string produto, CriarModuloRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Send(new CriarModuloCommand(produto, request.Codigo ?? string.Empty, request.Nome ?? string.Empty,
            request.Ordem ?? 0), ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/produtos/{produto}/modulos/{resultado.Value}", new CodigoCriado(resultado.Value))
            : this.ToHttp(resultado);
    }

    [HttpPatch("{produto}/modulos/{codigo}")]
    public async Task<IActionResult> EditarModulo(string produto, string codigo, EditarModuloRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new EditarModuloCommand(produto, codigo, request.Nome ?? string.Empty, request.Ordem ?? 0), ct));
    }
}

public sealed record CriarProdutoRequest(string? Codigo, string? Nome, string? PrefixoModulo);

public sealed record CriarModuloRequest(string? Codigo, string? Nome, int? Ordem);

public sealed record EditarModuloRequest(string? Nome, int? Ordem);

public sealed record RenomearProdutoRequest(string? Nome);

public sealed record DefinirSessaoProdutoRequest(
    int? TokenAcessoMinutos, int? ColaboradorOciosoMinutos, int? ColaboradorMaximoHoras, int? PrivilegiadaOciosoMinutos, int? PrivilegiadaMaximoHoras);

public sealed record CodigoCriado(string Codigo);

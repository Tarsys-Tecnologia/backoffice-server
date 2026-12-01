using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Consultas;

namespace Tarsys.Backoffice.Api.Controllers.Gestao;

/// <summary>Catálogo de produtos da Tarsys (spec 002, US4).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/produtos")]
public sealed class StaffProdutosController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct) => this.ToHttp(await dispatcher.Query(new ListarProdutosQuery(), ct));
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;

namespace Tarsys.Backoffice.Api.Controllers.Cobranca;

/// <summary>
/// Faturas da própria empresa pelo Administrador (spec 008, US3, FR-009, FR-021; contracts/minhas-faturas-api.openapi.yaml;
/// fluxo docs/front/20). Empresa e acesso vêm do token; o cargo é relido no banco a cada pedido.
/// </summary>
[ApiController]
[Authorize(Policy = MinhaEmpresa.PoliticaFinanceiro)]
[Route("api/v1/empresa/faturas")]
public sealed class MinhaEmpresaFaturasController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] string? situacao, CancellationToken ct, [FromQuery] int pagina = 1,
        [FromQuery] int tamanhoPagina = 20)
    {
        var (empresaId, acessoId) = QuemPede();
        return this.ToHttp(await dispatcher.Query(new ListarMinhasFaturasQuery(empresaId, acessoId, situacao, pagina, tamanhoPagina), ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        var (empresaId, acessoId) = QuemPede();
        return this.ToHttp(await dispatcher.Query(new ObterMinhaFaturaQuery(empresaId, acessoId, id), ct));
    }

    [HttpPost("{id:guid}/pix")]
    public async Task<IActionResult> PedirPix(Guid id, CancellationToken ct)
    {
        var (empresaId, acessoId) = QuemPede();
        return this.ToHttp(await dispatcher.Send(new PedirPixCommand(empresaId, acessoId, id), ct));
    }

    private (Guid EmpresaId, Guid AcessoId) QuemPede()
    {
        var (empresaId, solicitante) = MinhaEmpresa.QuemPede(User);
        return (empresaId, ((Solicitante.DoCliente)solicitante).AcessoId);
    }
}

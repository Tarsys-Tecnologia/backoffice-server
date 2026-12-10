using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Api.Controllers.Gestao;

/// <summary>
/// Faturas para o staff (spec 008, US5, FR-018, FR-019; cobranca-api.openapi.yaml; fluxo docs/front/19): lista, detalhe,
/// baixa manual, prorrogação e cancelamento com a versão lida (xmin).
/// </summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/faturas")]
public sealed class StaffFaturasController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] Guid? empresaId, [FromQuery] string? produto, [FromQuery] string? situacao,
        [FromQuery] bool? conferir, [FromQuery] DateOnly? vencimentoDe, [FromQuery] DateOnly? vencimentoAte, CancellationToken ct,
        [FromQuery] int pagina = 1, [FromQuery] int tamanho = 20) =>
        this.ToHttp(await dispatcher.Query(
            new ListarFaturasQuery(empresaId, produto, situacao, conferir, vencimentoDe, vencimentoAte, pagina, tamanho), ct));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct) => this.ToHttp(await dispatcher.Query(new ObterFaturaQuery(id), ct));

    [HttpPost("{id:guid}/{acao:regex(^(baixar|prorrogar|cancelar)$)}")]
    public async Task<IActionResult> Acao(Guid id, string acao, AcaoFaturaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ICommand<Unit> command = acao switch
        {
            "baixar" => new BaixarFaturaCommand(id, request.PagoEm, request.Observacao, request.Versao),
            "prorrogar" => new ProrrogarFaturaCommand(id, request.Vencimento, request.Motivo, request.Versao),
            _ => new CancelarFaturaCommand(id, request.Motivo, request.Versao),
        };
        return this.ToNoContent(await dispatcher.Send(command, ct));
    }
}

/// <summary>Corpo das três ações; cada uma usa só os campos dela (os outros são ignorados).</summary>
public sealed record AcaoFaturaRequest(DateTimeOffset? PagoEm, string? Observacao, DateOnly? Vencimento, string? Motivo, string? Versao);

using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;

namespace Tarsys.Backoffice.Api.Controllers.Integracao;

/// <summary>
/// Aviso do Mercado Pago quando uma order muda (spec 008, US3, FR-010; contracts/aviso-mercadopago.md, research R7).
/// Anônimo, com limite próprio por IP; a assinatura é conferida e a order é consultada no gateway, nunca lida do corpo.
/// </summary>
[ApiController]
[Route("api/v1/integracao/mercadopago/avisos")]
public sealed partial class AvisoMercadoPagoController(IDispatcher dispatcher, IGatewayPagamento gateway, TimeProvider relogio,
    ILogger<AvisoMercadoPagoController> logger) : ControllerBase
{
    private static readonly string[] _topicos = ["order", "orders"];

    [HttpPost]
    public async Task<IActionResult> Receber([FromQuery] string? type, [FromQuery(Name = "data.id")] string? dataId, CancellationToken ct)
    {
        var aviso = new AvisoRecebido(Request.Headers["x-signature"].ToString(), Request.Headers["x-request-id"].ToString(), dataId);
        if (string.IsNullOrWhiteSpace(dataId) || !gateway.AvisoAutentico(aviso, relogio.GetUtcNow()))
        {
            Recusado(logger);
            return Unauthorized();
        }

        if (!_topicos.Contains(type, StringComparer.OrdinalIgnoreCase))
        {
            OutroTopico(logger, type);
            return Ok();
        }

        var consulta = await gateway.ConsultarAsync(dataId, ct);
        if (!consulta.IsSuccess)
        {
            ConsultaFalhou(logger, dataId);
            return StatusCode(StatusCodes.Status500InternalServerError);
        }

        if (consulta.Value is not { } situacao)
        {
            Desconhecida(logger, dataId);
            return Ok();
        }

        var resultado = await dispatcher.Send(new RegistrarPagamentoGatewayCommand(situacao), ct);
        return resultado.IsSuccess ? Ok() : StatusCode(StatusCodes.Status500InternalServerError);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Aviso do Mercado Pago recusado: assinatura ausente, inválida ou fora da janela")]
    private static partial void Recusado(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Aviso do Mercado Pago de outro tópico ({Topico}) ignorado")]
    private static partial void OutroTopico(ILogger logger, string? topico);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Aviso do Mercado Pago: a consulta da order {IdExterno} falhou; o Mercado Pago reenvia")]
    private static partial void ConsultaFalhou(ILogger logger, string idExterno);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Aviso do Mercado Pago de order desconhecida no gateway: {IdExterno}")]
    private static partial void Desconhecida(ILogger logger, string idExterno);
}

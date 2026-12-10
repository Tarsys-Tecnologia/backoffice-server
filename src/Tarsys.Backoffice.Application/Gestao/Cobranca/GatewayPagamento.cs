using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Gestao.Cobranca;

/// <summary>
/// Pedido de cobrança Pix (spec 008, research R5). <see cref="CobrancaId"/> é a chave de idempotência no gateway;
/// <see cref="FaturaId"/> vai como referência externa. Valor em centavos.
/// </summary>
public sealed record PedidoCobranca(Guid CobrancaId, Guid FaturaId, long Valor, string Descricao, string EmailPagador, string? Documento,
    TimeSpan Validade);

/// <summary>Cobrança criada no gateway: id externo, copia-e-cola, imagem do QR (quando vier) e fim da validade.</summary>
public sealed record CobrancaCriada(string IdExterno, string CodigoPix, string? QrBase64, DateTimeOffset ExpiraEm);

public enum EstadoCobrancaGateway
{
    Pendente,
    Paga,
    Expirada,
    Cancelada,
}

/// <summary>O que o gateway diz da cobrança; <see cref="ValorPago"/> em centavos, só quando paga.</summary>
public sealed record SituacaoCobrancaGateway(string IdExterno, string? ReferenciaExterna, EstadoCobrancaGateway Estado, long? ValorPago,
    DateTimeOffset? PagaEm);

/// <summary>Cabeçalhos e id do aviso recebido, para conferir a assinatura (research R7).</summary>
public sealed record AvisoRecebido(string? Assinatura, string? IdRequisicao, string? IdDado);

/// <summary>
/// Porta do gateway de pagamento (spec 008, research R5). Implementação real na Infrastructure (Mercado Pago, HTTP sem SDK)
/// e uma falsa nos testes de integração: nenhum teste chama a internet.
/// </summary>
public interface IGatewayPagamento
{
    /// <summary>Nome gravado em <c>CobrancaGateway.Provedor</c>.</summary>
    string Provedor { get; }

    /// <summary>Cria a cobrança Pix; falha com <c>GATEWAY_INDISPONIVEL</c> quando o gateway não responde ou recusa.</summary>
    Task<Result<CobrancaCriada>> CriarCobrancaPixAsync(PedidoCobranca pedido, CancellationToken ct);

    /// <summary>Consulta a cobrança; <c>null</c> se o gateway não a conhece; falha com <c>GATEWAY_INDISPONIVEL</c>.</summary>
    Task<Result<SituacaoCobrancaGateway?>> ConsultarAsync(string idExterno, CancellationToken ct);

    /// <summary>Cancela a cobrança no gateway, por melhor esforço (falha só vai para o log).</summary>
    Task CancelarAsync(string idExterno, CancellationToken ct);

    /// <summary>O aviso veio mesmo do gateway (assinatura e janela de tempo)?</summary>
    bool AvisoAutentico(AvisoRecebido aviso, DateTimeOffset agora);
}

public static class ErrosGateway
{
    public static Error Indisponivel() =>
        new(Error.Codigos.GatewayIndisponivel, "O meio de pagamento não respondeu. Tente de novo em alguns minutos.");
}

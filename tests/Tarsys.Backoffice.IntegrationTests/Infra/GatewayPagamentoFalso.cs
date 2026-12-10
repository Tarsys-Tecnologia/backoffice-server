using System.Collections.Concurrent;
using System.Globalization;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Infrastructure.Pagamentos;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>
/// T001 (spec 008, research R5): o gateway em memória no lugar do Mercado Pago, para nenhum teste chamar a internet. Cria
/// cobranças com id previsível, deixa o teste "pagar", expirar ou derrubar o gateway, e gera o aviso assinado com o
/// segredo de teste, no mesmo formato do Mercado Pago (<c>x-signature</c>, <c>x-request-id</c>, <c>data.id</c>).
/// </summary>
public sealed class GatewayPagamentoFalso : IGatewayPagamento
{
    public const string SegredoAvisoTeste = "segredo-aviso-de-teste";

    private readonly ConcurrentDictionary<string, Registro> _cobrancas = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<PedidoCobranca> _pedidos = new();
    private readonly ConcurrentQueue<string> _canceladas = new();
    private int _sequencia;

    public string Provedor => GatewayMercadoPago.NomeProvedor;

    /// <summary>Gateway fora do ar: criar e consultar devolvem <c>GATEWAY_INDISPONIVEL</c>.</summary>
    public bool Indisponivel { get; set; }

    /// <summary>Relógio do falso (a validade das cobranças conta daqui).</summary>
    public Func<DateTimeOffset> Agora { get; set; } = () => DateTimeOffset.UtcNow;

    public IReadOnlyList<PedidoCobranca> Pedidos => [.. _pedidos];

    public IReadOnlyList<string> Canceladas => [.. _canceladas];

    public Task<Result<CobrancaCriada>> CriarCobrancaPixAsync(PedidoCobranca pedido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (Indisponivel)
        {
            return Task.FromResult(Result<CobrancaCriada>.Failure(ErrosGateway.Indisponivel()));
        }

        _pedidos.Enqueue(pedido);
        var id = string.Create(CultureInfo.InvariantCulture, $"ORDTST{Interlocked.Increment(ref _sequencia):D6}");
        var criada = new CobrancaCriada(id, $"00020101021226-pix-falso-{id}", "iVBORw0KGgo=", Agora() + pedido.Validade);
        _cobrancas[id] = new Registro(pedido, EstadoCobrancaGateway.Pendente, null, null);
        return Task.FromResult(Result<CobrancaCriada>.Success(criada));
    }

    public Task<Result<SituacaoCobrancaGateway?>> ConsultarAsync(string idExterno, CancellationToken ct)
    {
        if (Indisponivel)
        {
            return Task.FromResult(Result<SituacaoCobrancaGateway?>.Failure(ErrosGateway.Indisponivel()));
        }

        SituacaoCobrancaGateway? situacao = _cobrancas.TryGetValue(idExterno, out var registro)
            ? new SituacaoCobrancaGateway(idExterno, registro.Pedido.FaturaId.ToString(), registro.Estado, registro.ValorPago, registro.PagaEm)
            : null;
        return Task.FromResult(Result<SituacaoCobrancaGateway?>.Success(situacao));
    }

    public Task CancelarAsync(string idExterno, CancellationToken ct)
    {
        _canceladas.Enqueue(idExterno);
        if (_cobrancas.TryGetValue(idExterno, out var registro) && registro.Estado == EstadoCobrancaGateway.Pendente)
        {
            _cobrancas[idExterno] = registro with { Estado = EstadoCobrancaGateway.Cancelada };
        }

        return Task.CompletedTask;
    }

    public bool AvisoAutentico(AvisoRecebido aviso, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        return AvisoMercadoPago.Autentico(aviso.Assinatura, aviso.IdRequisicao, aviso.IdDado, SegredoAvisoTeste, agora);
    }

    /// <summary>O pagador pagou: o valor é o da cobrança, salvo se o teste disser outro.</summary>
    public void Pagar(string idExterno, long? valor = null, DateTimeOffset? pagaEm = null)
    {
        var registro = _cobrancas[idExterno];
        _cobrancas[idExterno] = registro with
        {
            Estado = EstadoCobrancaGateway.Paga,
            ValorPago = valor ?? registro.Pedido.Valor,
            PagaEm = pagaEm ?? Agora(),
        };
    }

    public void Expirar(string idExterno) =>
        _cobrancas[idExterno] = _cobrancas[idExterno] with { Estado = EstadoCobrancaGateway.Expirada };

    public EstadoCobrancaGateway Estado(string idExterno) => _cobrancas[idExterno].Estado;

    /// <summary>Cabeçalhos do aviso assinado com o segredo de teste (<paramref name="segredo"/> trocado = assinatura errada).</summary>
    public static (string Assinatura, string IdRequisicao) Assinar(string idExterno, DateTimeOffset quando, string segredo = SegredoAvisoTeste)
    {
        var idRequisicao = Guid.NewGuid().ToString();
        var ts = quando.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        return (AvisoMercadoPago.Assinar(segredo, idExterno, idRequisicao, ts), idRequisicao);
    }

    private sealed record Registro(PedidoCobranca Pedido, EstadoCobrancaGateway Estado, long? ValorPago, DateTimeOffset? PagaEm);
}

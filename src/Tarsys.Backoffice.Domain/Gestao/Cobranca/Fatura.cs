using System.Globalization;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Gestao.Cobranca;

public enum SituacaoFatura
{
    Aberta,
    Vencida,
    Paga,
    Cancelada,
}

public enum SituacaoCobranca
{
    Pendente,
    Paga,
    Expirada,
    Cancelada,
}

public enum FormaPagamento
{
    Gateway,
    Manual,
}

/// <summary>Lembretes já enviados (bits em <see cref="Fatura.LembretesEnviados"/>, research R8).</summary>
[Flags]
public enum Lembrete
{
    Nenhum = 0,

    /// <summary>No dia seguinte ao vencimento.</summary>
    Vencida = 1,

    /// <summary>Em vencimento + <c>cobranca.lembreteDias</c>.</summary>
    Dias = 2,
}

public enum ResultadoPagamento
{
    Pago,
    JaRegistrado,

    /// <summary>Valor diferente ou fatura já final: marcada para o staff conferir, sem baixa (FR-011).</summary>
    Conferencia,
}

/// <summary>Linha congelada da fatura (tabela <c>gestao.ItemFatura</c>).</summary>
public sealed class ItemFatura
{
    private ItemFatura()
    {
    }

    internal ItemFatura(Guid faturaId, int ordem, ItemMensalidade item) =>
        (FaturaId, Ordem, Tipo, Descricao, Quantidade, PrecoUnitario, Total) =
        (faturaId, ordem, item.Tipo, item.Descricao, item.Quantidade, item.PrecoUnitario, item.Total);

    public Guid FaturaId { get; private set; }
    public int Ordem { get; private set; }
    public TipoItemFatura Tipo { get; private set; }
    public string Descricao { get; private set; } = string.Empty;
    public int Quantidade { get; private set; }
    public long PrecoUnitario { get; private set; }
    public long Total { get; private set; }
}

/// <summary>Cobrança Pix pedida ao gateway (tabela <c>gestao.CobrancaGateway</c>). O <see cref="Entity.Id"/> é a chave de idempotência.</summary>
public sealed class CobrancaGateway : Entity
{
    private CobrancaGateway()
    {
    }

    internal CobrancaGateway(Guid id, Guid faturaId, string provedor, string idExterno, string codigoPix, string? qrBase64, long valor,
        DateTimeOffset expiraEm, DateTimeOffset agora) : base(id) =>
        (FaturaId, Provedor, IdExterno, CodigoPix, QrBase64, Valor, ExpiraEm, Situacao, CriadaEm) =
        (faturaId, provedor, idExterno, codigoPix, qrBase64, valor, expiraEm, SituacaoCobranca.Pendente, agora);

    public Guid FaturaId { get; private set; }
    public string Provedor { get; private set; } = string.Empty;
    public string IdExterno { get; private set; } = string.Empty;
    public string CodigoPix { get; private set; } = string.Empty;
    public string? QrBase64 { get; private set; }
    public long Valor { get; private set; }
    public DateTimeOffset ExpiraEm { get; private set; }
    public SituacaoCobranca Situacao { get; private set; }
    public DateTimeOffset CriadaEm { get; private set; }

    public bool Vigente(DateTimeOffset agora) => Situacao == SituacaoCobranca.Pendente && ExpiraEm > agora;

    internal void Mudar(SituacaoCobranca situacao) => Situacao = situacao;
}

/// <summary>Pagamento recebido (tabela <c>gestao.PagamentoFatura</c>); o do gateway é único por (provedor, id externo).</summary>
public sealed class PagamentoFatura : Entity
{
    private PagamentoFatura()
    {
    }

    internal PagamentoFatura(Guid faturaId, FormaPagamento forma, string? provedor, string? idExterno, long valor, DateTimeOffset pagoEm,
        string? observacao, Guid? registradoPor) =>
        (FaturaId, Forma, Provedor, IdExterno, Valor, PagoEm, Observacao, RegistradoPor) =
        (faturaId, forma, provedor, idExterno, valor, pagoEm, observacao, registradoPor);

    public Guid FaturaId { get; private set; }
    public FormaPagamento Forma { get; private set; }
    public string? Provedor { get; private set; }
    public string? IdExterno { get; private set; }
    public long Valor { get; private set; }
    public DateTimeOffset PagoEm { get; private set; }
    public string? Observacao { get; private set; }
    public Guid? RegistradoPor { get; private set; }
}

/// <summary>
/// Fatura mensal de uma licença (spec 008, research R4; uma fatura = uma licença, Q9). Itens congelados na geração (Q5),
/// cobranças Pix e pagamentos. Única por (licença, início do ciclo). Transições: <c>Aberta → Vencida | Paga | Cancelada</c>,
/// <c>Vencida → Paga | Cancelada</c>; prorrogar volta a <c>Aberta</c>; <c>Paga</c> e <c>Cancelada</c> são finais.
/// </summary>
public sealed class Fatura : Entity
{
    private static readonly CultureInfo _ptBr = CultureInfo.GetCultureInfo("pt-BR");
    private readonly List<ItemFatura> _itens = [];
    private readonly List<CobrancaGateway> _cobrancas = [];
    private readonly List<PagamentoFatura> _pagamentos = [];

    private Fatura()
    {
    }

    public Guid EmpresaId { get; private set; }
    public Guid LicencaId { get; private set; }
    public string Produto { get; private set; } = string.Empty;
    public DateOnly CicloInicio { get; private set; }
    public DateOnly CicloFim { get; private set; }
    public DateOnly Vencimento { get; private set; }
    public DateOnly VencimentoOriginal { get; private set; }
    public SituacaoFatura Situacao { get; private set; }
    public long Total { get; private set; }
    public bool Conferir { get; private set; }
    public string? MotivoConferencia { get; private set; }
    public int LembretesEnviados { get; private set; }
    public DateTimeOffset CriadaEm { get; private set; }
    public DateTimeOffset? PagaEm { get; private set; }
    public DateTimeOffset? CanceladaEm { get; private set; }
    public string? MotivoCancelamento { get; private set; }
    public string? MotivoProrrogacao { get; private set; }

    /// <summary>Token de concorrência otimista (no Postgres, a coluna de sistema <c>xmin</c>).</summary>
    public uint Versao { get; private set; }

    public IReadOnlyList<ItemFatura> Itens => _itens;
    public IReadOnlyList<CobrancaGateway> Cobrancas => _cobrancas;
    public IReadOnlyList<PagamentoFatura> Pagamentos => _pagamentos;

    public bool Final => Situacao is SituacaoFatura.Paga or SituacaoFatura.Cancelada;

    public static Result<Fatura> Criar(Guid empresaId, Guid licencaId, string produto, DateOnly cicloInicio, DateOnly cicloFim,
        DateOnly vencimento, IReadOnlyList<ItemMensalidade> itens, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(produto);
        ArgumentNullException.ThrowIfNull(itens);
        var total = itens.Sum(i => i.Total);
        if (total <= 0)
        {
            return new Error(Error.Codigos.RegraNegocio, "A fatura precisa ter total maior que zero.");
        }

        var fatura = new Fatura
        {
            EmpresaId = empresaId,
            LicencaId = licencaId,
            Produto = produto,
            CicloInicio = cicloInicio,
            CicloFim = cicloFim,
            Vencimento = vencimento,
            VencimentoOriginal = vencimento,
            Situacao = SituacaoFatura.Aberta,
            Total = total,
            CriadaEm = agora,
        };
        fatura._itens.AddRange(itens.Select((item, indice) => new ItemFatura(fatura.Id, indice + 1, item)));
        return Result<Fatura>.Success(fatura);
    }

    /// <summary>Nulo se a fatura aceita cobrança e ações do staff; <c>CONFLITO</c> se já é final.</summary>
    public Error? PodeCobrar() =>
        Final ? new Error(Error.Codigos.Conflito, $"A fatura está {Situacao} e não aceita mais esta ação.") : null;

    /// <summary>Aberta com vencimento antes de hoje passa a Vencida. Devolve se mudou.</summary>
    public bool MarcarVencida(DateOnly hoje)
    {
        if (Situacao != SituacaoFatura.Aberta || Vencimento >= hoje)
        {
            return false;
        }

        Situacao = SituacaoFatura.Vencida;
        return true;
    }

    public Result<Unit> Prorrogar(DateOnly novoVencimento, string motivo, DateOnly hoje, DateTimeOffset agora)
    {
        _ = agora;
        if (PodeCobrar() is { } erro)
        {
            return erro;
        }

        var erros = new Dictionary<string, string[]>();
        if (novoVencimento <= hoje)
        {
            erros["vencimento"] = ["O novo vencimento precisa ser depois de hoje."];
        }

        var texto = motivo?.Trim() ?? string.Empty;
        if (texto.Length is < 3 or > 200)
        {
            erros["motivo"] = ["Escreva o motivo (3 a 200 caracteres)."];
        }

        if (erros.Count > 0)
        {
            return Error.Validacao(erros);
        }

        (Vencimento, MotivoProrrogacao, Situacao) = (novoVencimento, texto, SituacaoFatura.Aberta);
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Cancela; devolve os ids externos das cobranças pendentes, para cancelar no gateway.</summary>
    public Result<IReadOnlyList<string>> Cancelar(string motivo, DateTimeOffset agora)
    {
        if (PodeCobrar() is { } erro)
        {
            return erro;
        }

        var texto = motivo?.Trim() ?? string.Empty;
        if (texto.Length is < 3 or > 200)
        {
            return Error.Validacao(new Dictionary<string, string[]> { ["motivo"] = ["Escreva o motivo (3 a 200 caracteres)."] });
        }

        (Situacao, CanceladaEm, MotivoCancelamento) = (SituacaoFatura.Cancelada, agora, texto);
        return Result<IReadOnlyList<string>>.Success(CancelarPendentes());
    }

    public CobrancaGateway? CobrancaVigente(DateTimeOffset agora) => _cobrancas.FirstOrDefault(c => c.Vigente(agora));

    public Result<CobrancaGateway> AdicionarCobranca(Guid id, string provedor, string idExterno, string codigoPix, string? qrBase64,
        DateTimeOffset expiraEm, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provedor);
        ArgumentException.ThrowIfNullOrWhiteSpace(idExterno);
        ArgumentException.ThrowIfNullOrWhiteSpace(codigoPix);
        if (PodeCobrar() is { } erro)
        {
            return erro;
        }

        if (CobrancaVigente(agora) is not null)
        {
            return new Error(Error.Codigos.Conflito, "A fatura já tem uma cobrança Pix válida.");
        }

        ExpirarCobrancas(agora);
        var cobranca = new CobrancaGateway(id, Id, provedor, idExterno, codigoPix, qrBase64, Total, expiraEm, agora);
        _cobrancas.Add(cobranca);
        return Result<CobrancaGateway>.Success(cobranca);
    }

    /// <summary>Pendentes com validade vencida passam a Expirada.</summary>
    public void ExpirarCobrancas(DateTimeOffset agora)
    {
        foreach (var cobranca in _cobrancas.Where(c => c.Situacao == SituacaoCobranca.Pendente && c.ExpiraEm <= agora))
        {
            cobranca.Mudar(SituacaoCobranca.Expirada);
        }
    }

    /// <summary>O gateway disse que a cobrança expirou ou foi cancelada (aviso ou conciliação).</summary>
    public void EncerrarCobranca(string idExterno, SituacaoCobranca situacao)
    {
        if (_cobrancas.FirstOrDefault(c => c.IdExterno == idExterno) is { Situacao: SituacaoCobranca.Pendente } cobranca)
        {
            cobranca.Mudar(situacao);
        }
    }

    /// <summary>Pagamento confirmado pelo gateway (FR-010, FR-011): idempotente pelo id externo.</summary>
    public ResultadoPagamento RegistrarPagamentoGateway(string provedor, string idExterno, long valor, DateTimeOffset pagoEm, DateTimeOffset agora)
    {
        _ = agora;
        if (_pagamentos.Any(p => p.Provedor == provedor && p.IdExterno == idExterno))
        {
            return ResultadoPagamento.JaRegistrado;
        }

        if (Final)
        {
            MarcarConferencia($"Pagamento de {Reais(valor)} recebido pelo gateway ({idExterno}) com a fatura {Situacao}.");
            return ResultadoPagamento.Conferencia;
        }

        if (valor != Total)
        {
            MarcarConferencia($"Valor pago {Reais(valor)} diferente do total {Reais(Total)} ({idExterno}).");
            return ResultadoPagamento.Conferencia;
        }

        _pagamentos.Add(new PagamentoFatura(Id, FormaPagamento.Gateway, provedor, idExterno, valor, pagoEm, null, null));
        if (_cobrancas.FirstOrDefault(c => c.IdExterno == idExterno) is { } cobranca)
        {
            cobranca.Mudar(SituacaoCobranca.Paga);
        }

        (Situacao, PagaEm) = (SituacaoFatura.Paga, pagoEm);
        CancelarPendentes();
        return ResultadoPagamento.Pago;
    }

    /// <summary>Baixa manual do staff (FR-019); devolve os ids externos das cobranças pendentes, para cancelar no gateway.</summary>
    public Result<IReadOnlyList<string>> BaixarManual(DateTimeOffset pagoEm, string observacao, Guid? registradoPor, DateTimeOffset agora)
    {
        _ = agora;
        if (PodeCobrar() is { } erro)
        {
            return erro;
        }

        var texto = observacao?.Trim() ?? string.Empty;
        if (texto.Length is < 3 or > 500)
        {
            return Error.Validacao(new Dictionary<string, string[]> { ["observacao"] = ["Escreva como foi pago (3 a 500 caracteres)."] });
        }

        _pagamentos.Add(new PagamentoFatura(Id, FormaPagamento.Manual, null, null, Total, pagoEm, texto, registradoPor));
        (Situacao, PagaEm) = (SituacaoFatura.Paga, pagoEm);
        return Result<IReadOnlyList<string>>.Success(CancelarPendentes());
    }

    /// <summary>Marca o lembrete como enviado; devolve <c>false</c> se já tinha ido.</summary>
    public bool MarcarLembrete(Lembrete lembrete)
    {
        if ((LembretesEnviados & (int)lembrete) != 0)
        {
            return false;
        }

        LembretesEnviados |= (int)lembrete;
        return true;
    }

    private List<string> CancelarPendentes()
    {
        var pendentes = _cobrancas.Where(c => c.Situacao == SituacaoCobranca.Pendente).ToList();
        pendentes.ForEach(c => c.Mudar(SituacaoCobranca.Cancelada));
        return [.. pendentes.Select(c => c.IdExterno)];
    }

    private void MarcarConferencia(string motivo) => (Conferir, MotivoConferencia) = (true, motivo);

    private static string Reais(long centavos) => (centavos / 100m).ToString("C", _ptBr);
}

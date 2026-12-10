using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;

namespace Tarsys.Backoffice.Application.Gestao.Features.Cobranca;

public sealed record FaturaResumoDto(
    Guid Id,
    Guid EmpresaId,
    string EmpresaCodigo,
    Guid LicencaId,
    string Produto,
    DateOnly CicloInicio,
    DateOnly CicloFim,
    DateOnly Vencimento,
    string Situacao,
    long Total,
    bool Conferir,
    DateOnly? SuspensaoPrevistaEm);

public sealed record PaginaFaturasDto(IReadOnlyList<FaturaResumoDto> Itens, int Total);

public sealed record CobrancaDto(Guid Id, string Provedor, string IdExterno, string Situacao, DateTimeOffset ExpiraEm);

public sealed record PagamentoDto(string Forma, long Valor, DateTimeOffset PagoEm, string? Observacao);

/// <summary>Detalhe da fatura para o staff (FR-018), com cobranças, pagamentos e motivos.</summary>
public sealed record FaturaDetalheDto(
    Guid Id,
    Guid EmpresaId,
    string EmpresaCodigo,
    Guid LicencaId,
    string Produto,
    DateOnly CicloInicio,
    DateOnly CicloFim,
    DateOnly Vencimento,
    string Situacao,
    long Total,
    bool Conferir,
    DateOnly? SuspensaoPrevistaEm,
    DateOnly VencimentoOriginal,
    IReadOnlyList<ItemMensalidadeDto> Itens,
    IReadOnlyList<CobrancaDto> Cobrancas,
    IReadOnlyList<PagamentoDto> Pagamentos,
    string? MotivoConferencia,
    string? MotivoCancelamento,
    string? MotivoProrrogacao,
    DateTimeOffset? PagaEm,
    string Versao);

/// <summary>Fatura vista pelo Administrador do cliente (FR-021): sem cobranças, pagamentos nem observações internas.</summary>
public sealed record FaturaClienteDto(
    Guid Id,
    Guid EmpresaId,
    string EmpresaCodigo,
    Guid LicencaId,
    string Produto,
    DateOnly CicloInicio,
    DateOnly CicloFim,
    DateOnly Vencimento,
    string Situacao,
    long Total,
    bool Conferir,
    DateOnly? SuspensaoPrevistaEm,
    IReadOnlyList<ItemMensalidadeDto> Itens,
    DateTimeOffset? PagaEm);

public sealed record FiltroFaturas(Guid? EmpresaId, string? Produto, string? Situacao, bool? Conferir, DateOnly? VencimentoDe, DateOnly? VencimentoAte,
    int Pagina, int Tamanho);

/// <summary>Leitura das faturas por projeção (porta; AsNoTracking na Infrastructure). <c>SuspensaoPrevistaEm</c> vem nulo daqui.</summary>
public interface IConsultasCobranca
{
    Task<PaginaFaturasDto> ListarAsync(FiltroFaturas filtro, CancellationToken ct);

    Task<FaturaDetalheDto?> ObterAsync(Guid id, CancellationToken ct);
}

internal static class SuspensaoPrevista
{
    /// <summary>Data da suspensão das faturas em aberto (vencimento + tolerância da empresa + 1, FR-015).</summary>
    internal static async Task<IReadOnlyList<FaturaResumoDto>> PreencherAsync(IReadOnlyList<FaturaResumoDto> faturas, Faturamento faturamento,
        CancellationToken ct)
    {
        var tolerancias = new Dictionary<Guid, int>();
        var resultado = new List<FaturaResumoDto>(faturas.Count);
        foreach (var fatura in faturas)
        {
            resultado.Add(fatura with { SuspensaoPrevistaEm = await CalcularAsync(fatura.EmpresaId, fatura.Situacao, fatura.Vencimento) });
        }

        return resultado;

        async Task<DateOnly?> CalcularAsync(Guid empresaId, string situacao, DateOnly vencimento)
        {
            if (situacao is not (nameof(SituacaoFatura.Aberta) or nameof(SituacaoFatura.Vencida)))
            {
                return null;
            }

            if (!tolerancias.TryGetValue(empresaId, out var tolerancia))
            {
                tolerancia = await faturamento.ParametroAsync(Faturamento.Tolerancia, empresaId, ct).ConfigureAwait(false);
                tolerancias[empresaId] = tolerancia;
            }

            return Inadimplencia.SuspensaoPrevistaEm(vencimento, tolerancia);
        }
    }

    internal static async Task<DateOnly?> DaFaturaAsync(Guid empresaId, string situacao, DateOnly vencimento, Faturamento faturamento,
        CancellationToken ct) =>
        situacao is nameof(SituacaoFatura.Aberta) or nameof(SituacaoFatura.Vencida)
            ? Inadimplencia.SuspensaoPrevistaEm(vencimento, await faturamento.ParametroAsync(Faturamento.Tolerancia, empresaId, ct).ConfigureAwait(false))
            : null;
}

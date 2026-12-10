using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Leitura das faturas por projeção, sem rastreio (spec 008, US3 e US5).</summary>
public sealed class ConsultasCobranca(GestaoDbContext contexto) : IConsultasCobranca
{
    public async Task<PaginaFaturasDto> ListarAsync(FiltroFaturas filtro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var faturas = contexto.Set<Fatura>().AsNoTracking();
        if (filtro.EmpresaId is { } empresaId)
        {
            faturas = faturas.Where(f => f.EmpresaId == empresaId);
        }

        if (filtro.Produto is { } produto)
        {
            faturas = faturas.Where(f => f.Produto == produto);
        }

        if (filtro.Situacao is { } situacao && Enum.TryParse<SituacaoFatura>(situacao, out var s))
        {
            faturas = faturas.Where(f => f.Situacao == s);
        }

        if (filtro.Conferir is { } conferir)
        {
            faturas = faturas.Where(f => f.Conferir == conferir);
        }

        if (filtro.VencimentoDe is { } de)
        {
            faturas = faturas.Where(f => f.Vencimento >= de);
        }

        if (filtro.VencimentoAte is { } ate)
        {
            faturas = faturas.Where(f => f.Vencimento <= ate);
        }

        var total = await faturas.CountAsync(ct).ConfigureAwait(false);
        var linhas = await faturas
            .Join(contexto.Set<Empresa>(), f => f.EmpresaId, e => e.Id, (f, e) => new { f, e.Codigo })
            .OrderByDescending(x => x.f.Vencimento).ThenBy(x => x.Codigo)
            .Skip((filtro.Pagina - 1) * filtro.Tamanho).Take(filtro.Tamanho)
            .Select(x => new FaturaResumoDto(x.f.Id, x.f.EmpresaId, x.Codigo, x.f.LicencaId, x.f.Produto, x.f.CicloInicio, x.f.CicloFim,
                x.f.Vencimento, x.f.Situacao.ToString(), x.f.Total, x.f.Conferir, null))
            .ToListAsync(ct).ConfigureAwait(false);
        return new PaginaFaturasDto(linhas, total);
    }

    public async Task<FaturaDetalheDto?> ObterAsync(Guid id, CancellationToken ct)
    {
        var fatura = await contexto.Set<Fatura>().AsNoTracking().Include(f => f.Itens).Include(f => f.Cobrancas).Include(f => f.Pagamentos)
            .AsSplitQuery().SingleOrDefaultAsync(f => f.Id == id, ct).ConfigureAwait(false);
        if (fatura is null)
        {
            return null;
        }

        var codigo = await contexto.Set<Empresa>().AsNoTracking().Where(e => e.Id == fatura.EmpresaId).Select(e => e.Codigo)
            .SingleAsync(ct).ConfigureAwait(false);
        return new FaturaDetalheDto(fatura.Id, fatura.EmpresaId, codigo, fatura.LicencaId, fatura.Produto, fatura.CicloInicio, fatura.CicloFim,
            fatura.Vencimento, fatura.Situacao.ToString(), fatura.Total, fatura.Conferir, null, fatura.VencimentoOriginal,
            [.. fatura.Itens.OrderBy(i => i.Ordem).Select(i => new ItemMensalidadeDto(i.Tipo.ToString(), i.Descricao, i.Quantidade, i.PrecoUnitario, i.Total))],
            [.. fatura.Cobrancas.OrderBy(c => c.CriadaEm).Select(c => new CobrancaDto(c.Id, c.Provedor, c.IdExterno, c.Situacao.ToString(), c.ExpiraEm))],
            [.. fatura.Pagamentos.OrderBy(p => p.PagoEm).Select(p => new PagamentoDto(p.Forma.ToString(), p.Valor, p.PagoEm, p.Observacao))],
            fatura.MotivoConferencia, fatura.MotivoCancelamento, fatura.MotivoProrrogacao, fatura.PagaEm,
            fatura.Versao.ToString(CultureInfo.InvariantCulture));
    }
}

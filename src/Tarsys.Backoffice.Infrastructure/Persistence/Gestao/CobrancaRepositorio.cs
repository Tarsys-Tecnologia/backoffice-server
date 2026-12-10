using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Escrita da cobrança pelo contexto da Gestao (spec 008; entra na transação do command).</summary>
public sealed class CobrancaRepositorio(GestaoDbContext contexto) : ICobrancaRepositorio
{
    public Task<Plano?> ObterPlanoAsync(Guid id, CancellationToken ct) =>
        contexto.Set<Plano>().Include("_modulos").SingleOrDefaultAsync(p => p.Id == id, ct);

    public Task<Plano?> LerPlanoAsync(Guid id, CancellationToken ct) =>
        contexto.Set<Plano>().AsNoTracking().Include("_modulos").SingleOrDefaultAsync(p => p.Id == id, ct);

    public void DefinirVersaoEsperada(Plano plano, uint versao) =>
        contexto.Entry(plano).Property(p => p.Versao).OriginalValue = versao;

    public Task<bool> ProdutoLicenciavelAsync(string produto, CancellationToken ct) =>
        contexto.Set<ProdutoTarsys>().AnyAsync(p => p.Codigo == produto && p.Licenciavel, ct);

    public async Task<IReadOnlyList<string>> ModulosDoProdutoAsync(string produto, CancellationToken ct) =>
        await contexto.Set<Modulo>().AsNoTracking().Where(m => m.Produto == produto).OrderBy(m => m.Ordem)
            .Select(m => m.Codigo).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<PrecoExtra>> PrecosExtrasAsync(string produto, CancellationToken ct) =>
        await contexto.Set<PrecoExtra>().Where(p => p.Produto == produto).OrderBy(p => p.Tipo).ThenBy(p => p.Item)
            .ToListAsync(ct).ConfigureAwait(false);

    public void SubstituirPrecosExtras(IReadOnlyList<PrecoExtra> atuais, IReadOnlyList<PrecoExtra> novos)
    {
        contexto.Set<PrecoExtra>().RemoveRange(atuais);
        contexto.Set<PrecoExtra>().AddRange(novos);
    }

    public Task<Licenca?> ObterLicencaAsync(Guid id, CancellationToken ct) =>
        contexto.Set<Licenca>().SingleOrDefaultAsync(l => l.Id == id, ct);

    public Task<Empresa?> LerEmpresaAsync(Guid id, CancellationToken ct) =>
        contexto.Set<Empresa>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct);

    public async Task<IReadOnlyList<string>> LigadosPorExcecaoAsync(Guid empresaId, string produto, CancellationToken ct) =>
        await (from excecao in contexto.Set<ModuloEmpresa>().AsNoTracking()
               join modulo in contexto.Set<Modulo>().AsNoTracking() on excecao.Modulo equals modulo.Codigo
               where excecao.EmpresaId == empresaId && excecao.Ligado && modulo.Produto == produto
               select excecao.Modulo)
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<Fatura?> ObterFaturaAsync(Guid id, CancellationToken ct) =>
        contexto.Set<Fatura>().Include(f => f.Itens).Include(f => f.Cobrancas).Include(f => f.Pagamentos).AsSplitQuery()
            .SingleOrDefaultAsync(f => f.Id == id, ct);

    public async Task<Fatura?> FaturaDaCobrancaAsync(string provedor, string idExterno, CancellationToken ct)
    {
        var faturaId = await contexto.Set<CobrancaGateway>().AsNoTracking()
            .Where(c => c.Provedor == provedor && c.IdExterno == idExterno).Select(c => (Guid?)c.FaturaId)
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return faturaId is { } id ? await ObterFaturaAsync(id, ct).ConfigureAwait(false) : null;
    }

    public void AdicionarFatura(Fatura fatura) => contexto.Set<Fatura>().Add(fatura);

    public void DefinirVersaoEsperada(Fatura fatura, uint versao) =>
        contexto.Entry(fatura).Property(f => f.Versao).OriginalValue = versao;

    public async Task<IReadOnlyList<Guid>> LicencasComVencimentoAteAsync(DateOnly ate, CancellationToken ct) =>
        await contexto.Set<Licenca>().AsNoTracking()
            .Where(l => l.Status == StatusLicenca.Ativa && l.DiaVencimento != null && l.ProximoVencimento <= ate)
            .OrderBy(l => l.ProximoVencimento).Select(l => l.Id)
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<bool> FaturaDoCicloExisteAsync(Guid licencaId, DateOnly cicloInicio, CancellationToken ct) =>
        contexto.Set<Fatura>().AnyAsync(f => f.LicencaId == licencaId && f.CicloInicio == cicloInicio, ct);

    public async Task<IReadOnlyList<Guid>> FaturasAsync(SituacaoFatura situacao, DateOnly vencimentoAntesDe, CancellationToken ct) =>
        await contexto.Set<Fatura>().AsNoTracking()
            .Where(f => f.Situacao == situacao && f.Vencimento < vencimentoAntesDe)
            .OrderBy(f => f.Vencimento).Select(f => f.Id)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> FaturasComCobrancaPendenteAsync(int maximo, CancellationToken ct) =>
        await contexto.Set<CobrancaGateway>().AsNoTracking()
            .Where(c => c.Situacao == SituacaoCobranca.Pendente)
            .GroupBy(c => c.FaturaId).Select(g => new { FaturaId = g.Key, Desde = g.Min(c => c.CriadaEm) })
            .OrderBy(g => g.Desde).Take(maximo).Select(g => g.FaturaId)
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<bool> TemOutraVencidaAsync(Guid licencaId, Guid exceto, CancellationToken ct) =>
        contexto.Set<Fatura>().AnyAsync(f => f.LicencaId == licencaId && f.Id != exceto && f.Situacao == SituacaoFatura.Vencida, ct);

    public async Task<bool> TravarEtapaAsync(string etapa, CancellationToken ct)
    {
        var travou = await contexto.Database
            .SqlQuery<bool>($"select pg_try_advisory_xact_lock(hashtext({etapa})) as \"Value\"")
            .SingleAsync(ct).ConfigureAwait(false);
        return travou;
    }
}

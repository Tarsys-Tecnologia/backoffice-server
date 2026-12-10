using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Implementa <see cref="IGestaoConsulta"/> com projeção e sem rastreamento (research R11 da spec 003).</summary>
public sealed class GestaoConsulta(GestaoDbContext contexto, IParametros parametros) : IGestaoConsulta
{
    public async Task<IReadOnlyDictionary<string, DateOnly>> SuspensoesPrevistasAsync(Guid empresaId, CancellationToken ct)
    {
        var vencidas = await contexto.Set<Fatura>().AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && f.Situacao == SituacaoFatura.Vencida)
            .GroupBy(f => f.Produto)
            .Select(g => new { Produto = g.Key, Vencimento = g.Min(f => f.Vencimento) })
            .ToListAsync(ct).ConfigureAwait(false);
        if (vencidas.Count == 0)
        {
            return new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        }

        var tolerancia = await parametros.ObterAsync<int>("cobranca.toleranciaDias", empresaId, ct).ConfigureAwait(false);
        return vencidas.ToDictionary(v => v.Produto, v => Inadimplencia.SuspensaoPrevistaEm(v.Vencimento, tolerancia), StringComparer.Ordinal);
    }

    public async Task<IReadOnlyDictionary<string, LimitesConsulta>> LimitesAsync(Guid empresaId, CancellationToken ct)
    {
        var licencas = await contexto.Set<Licenca>().AsNoTracking()
            .Where(l => l.EmpresaId == empresaId && l.Status != StatusLicenca.Cancelada)
            .Select(l => new { l.Produto, l.PlanoId, l.LimitesSobrescritos })
            .ToListAsync(ct).ConfigureAwait(false);
        var efetivo = new EfetivoDaEmpresa(contexto);
        var porProduto = new Dictionary<string, LimitesConsulta>(StringComparer.Ordinal);
        foreach (var licenca in licencas)
        {
            var limites = await efetivo.LimitesAsync(licenca.PlanoId, licenca.LimitesSobrescritos, ct).ConfigureAwait(false);
            porProduto[licenca.Produto] = new LimitesConsulta(
                limites.TryGetValue(CatalogoLimites.MaxUsuarios, out var usuarios) ? usuarios : null,
                limites.TryGetValue(CatalogoLimites.MaxUnidades, out var unidades) ? unidades : null);
        }

        return porProduto;
    }

    public Task<EmpresaConsulta?> ObterEmpresaPorCodigoAsync(string codigo, CancellationToken ct)
    {
        var normalizado = (codigo ?? string.Empty).Trim().ToUpperInvariant();
        return contexto.Set<Empresa>().AsNoTracking()
            .Where(e => e.Codigo == normalizado)
            .Select(e => new EmpresaConsulta(e.Id, e.Codigo, e.Nome, e.Status == StatusEmpresa.Ativa))
            .SingleOrDefaultAsync(ct);
    }

    public Task<EmpresaConsulta?> ObterEmpresaAsync(Guid empresaId, CancellationToken ct) =>
        contexto.Set<Empresa>().AsNoTracking()
            .Where(e => e.Id == empresaId)
            .Select(e => new EmpresaConsulta(e.Id, e.Codigo, e.Nome, e.Status == StatusEmpresa.Ativa))
            .SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<EmpresaConsulta>> EmpresasAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        await contexto.Set<Empresa>().AsNoTracking()
            .Where(e => ids.Contains(e.Id))
            .Select(e => new EmpresaConsulta(e.Id, e.Codigo, e.Nome, e.Status == StatusEmpresa.Ativa))
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> UnidadesAtivasAsync(Guid empresaId, CancellationToken ct) =>
        await contexto.Set<Unidade>().AsNoTracking()
            .Where(u => u.EmpresaId == empresaId && u.Ativa)
            .OrderBy(u => u.CriadaEm)
            .Select(u => u.Id)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<UnidadeConsulta>> UnidadesAsync(Guid empresaId, CancellationToken ct) =>
        await contexto.Set<Unidade>().AsNoTracking()
            .Where(u => u.EmpresaId == empresaId)
            .OrderBy(u => u.CriadaEm)
            .ThenBy(u => u.Nome)
            .Select(u => new UnidadeConsulta(u.Id, u.Nome, u.Ativa))
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<LicencaConsulta>> LicencasNaoCanceladasAsync(Guid empresaId, CancellationToken ct)
    {
        var licencas = await contexto.Set<Licenca>().AsNoTracking()
            .Where(l => l.EmpresaId == empresaId && l.Status != StatusLicenca.Cancelada)
            .OrderBy(l => l.Produto)
            .Select(l => new { l.Produto, l.Status, l.ValidaAte })
            .ToListAsync(ct).ConfigureAwait(false);
        return licencas.ConvertAll(l => new LicencaConsulta(l.Produto, l.Status.ToString(), l.ValidaAte));
    }

    public async Task<LicencaConsulta?> LicencaNaoCanceladaAsync(Guid empresaId, string produto, CancellationToken ct) =>
        (await LicencasNaoCanceladasAsync(empresaId, ct).ConfigureAwait(false))
            .SingleOrDefault(l => string.Equals(l.Produto, produto, StringComparison.Ordinal));
}

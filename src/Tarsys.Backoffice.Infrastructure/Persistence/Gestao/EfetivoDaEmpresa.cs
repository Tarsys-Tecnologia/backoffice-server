using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Parametros;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>
/// Módulos e limites efetivos de uma empresa num produto (spec 007, R2, R5, R11), lidos sem rastreamento. Usado pela
/// configuração e pelo <c>TenantProvisionado</c> para os dois mostrarem o mesmo.
/// </summary>
internal sealed class EfetivoDaEmpresa(GestaoDbContext contexto)
{
    public Task<string> PrefixoDoProdutoAsync(string produto, CancellationToken ct) =>
        contexto.Set<ProdutoTarsys>().AsNoTracking().Where(p => p.Codigo == produto).Select(p => p.PrefixoModulo).SingleAsync(ct);

    /// <summary>(plano ∪ ligados) − desligados, em ordem ordinal. Licença sem plano (banco sem a migração de dados): todos os do produto.</summary>
    public async Task<IReadOnlyList<string>> ModulosAsync(Guid empresaId, Guid? planoId, string produto, CancellationToken ct)
    {
        List<string> doPlano = planoId is { } id
            ? await contexto.Set<PlanoModulo>().AsNoTracking().Where(m => m.PlanoId == id).Select(m => m.Modulo)
                .ToListAsync(ct).ConfigureAwait(false)
            : await contexto.Set<Modulo>().AsNoTracking().Where(m => m.Produto == produto).Select(m => m.Codigo)
                .ToListAsync(ct).ConfigureAwait(false);
        var prefixo = await PrefixoDoProdutoAsync(produto, ct).ConfigureAwait(false);
        var excecoes = await contexto.Set<ModuloEmpresa>().AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && e.Modulo.StartsWith(prefixo))
            .Select(e => new { e.Modulo, e.Ligado })
            .ToListAsync(ct).ConfigureAwait(false);
        return ModulosEfetivos.Calcular(doPlano, excecoes.Select(e => (e.Modulo, e.Ligado)));
    }

    /// <summary>
    /// Definições dos módulos com o prefixo, em ordem ordinal de chave, com o valor resolvido Empresa → Plano → Sistema
    /// (spec 007, R7, R11). Sem plano (licença sem plano ou sem licença), o nível Plano fica vazio.
    /// </summary>
    public async Task<IReadOnlyList<(ParametroDefinicao Definicao, ParametroResolvido Resolvido)>> ParametrosAsync(
        Guid empresaId, Guid? planoId, string prefixoModulo, CancellationToken ct)
    {
        var definicoes = await contexto.Set<ParametroDefinicao>().AsNoTracking()
            .Where(d => d.Modulo.StartsWith(prefixoModulo))
            .ToListAsync(ct).ConfigureAwait(false);
        if (definicoes.Count == 0)
        {
            return [];
        }

        var ids = definicoes.Select(d => d.Id).ToList();
        var valores = await contexto.Set<ParametroValor>().AsNoTracking()
            .Where(v => ids.Contains(v.DefinicaoId)
                && ((v.Escopo == EscopoParametro.Empresa && v.EscopoId == empresaId)
                    || (planoId != null && v.Escopo == EscopoParametro.Plano && v.EscopoId == planoId)))
            .Select(v => new { v.DefinicaoId, v.Escopo, v.Valor })
            .ToListAsync(ct).ConfigureAwait(false);
        var daEmpresa = valores.Where(v => v.Escopo == EscopoParametro.Empresa).ToDictionary(v => v.DefinicaoId, v => v.Valor);
        var doPlano = valores.Where(v => v.Escopo == EscopoParametro.Plano).ToDictionary(v => v.DefinicaoId, v => v.Valor);
        return [.. definicoes
            .OrderBy(d => d.Chave, StringComparer.Ordinal)
            .Select(d => (d, ResolucaoParametro.Resolver(daEmpresa.GetValueOrDefault(d.Id), doPlano.GetValueOrDefault(d.Id), d.ValorPadrao)))];
    }

    /// <summary>Sobrescrita da licença, senão o limite do plano; chave ausente nos dois = sem limite.</summary>
    public async Task<IReadOnlyDictionary<string, int>> LimitesAsync(Guid? planoId, IReadOnlyDictionary<string, int> sobrescrita, CancellationToken ct)
    {
        var doPlano = planoId is { } id
            ? await contexto.Set<Plano>().AsNoTracking().Where(p => p.Id == id).Select(p => p.Limites).SingleOrDefaultAsync(ct).ConfigureAwait(false)
            : null;
        return CatalogoLimites.Efetivos(doPlano ?? new SortedDictionary<string, int>(StringComparer.Ordinal), sobrescrita);
    }
}

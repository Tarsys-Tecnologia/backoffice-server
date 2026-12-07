using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>
/// Módulos e limites efetivos de uma empresa num produto (spec 007, R2, R5, R11), lidos sem rastreamento. Usado pela
/// configuração e pelo <c>TenantProvisionado</c> para os dois mostrarem o mesmo.
/// </summary>
internal sealed class EfetivoDaEmpresa(GestaoDbContext contexto)
{
    /// <summary>(plano ∪ ligados) − desligados, em ordem ordinal. Licença sem plano (banco sem a migração de dados): todos os do produto.</summary>
    public async Task<IReadOnlyList<string>> ModulosAsync(Guid empresaId, Guid? planoId, string produto, CancellationToken ct)
    {
        List<string> doPlano = planoId is { } id
            ? await contexto.Set<PlanoModulo>().AsNoTracking().Where(m => m.PlanoId == id).Select(m => m.Modulo)
                .ToListAsync(ct).ConfigureAwait(false)
            : await contexto.Set<Modulo>().AsNoTracking().Where(m => m.Produto == produto).Select(m => m.Codigo)
                .ToListAsync(ct).ConfigureAwait(false);
        var prefixo = Plano.PrefixoModulo(produto);
        var excecoes = await contexto.Set<ModuloEmpresa>().AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && e.Modulo.StartsWith(prefixo))
            .Select(e => new { e.Modulo, e.Ligado })
            .ToListAsync(ct).ConfigureAwait(false);
        return ModulosEfetivos.Calcular(doPlano, excecoes.Select(e => (e.Modulo, e.Ligado)));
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

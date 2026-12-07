using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Leituras para os avisos aos produtos (spec 004, research R2), sem rastreamento.</summary>
public sealed class ProdutosDaEmpresa(GestaoDbContext contexto) : IProdutosDaEmpresa
{
    public async Task<IReadOnlyList<string>> LicenciadosAsync(Guid empresaId, CancellationToken ct) =>
        await contexto.Set<Licenca>().AsNoTracking()
            .Where(l => l.EmpresaId == empresaId && l.Status != StatusLicenca.Cancelada)
            .Select(l => l.Produto).Distinct().OrderBy(p => p)
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<IReadOnlyList<string>> ModulosEfetivosAsync(Guid empresaId, Guid? planoId, string produto, CancellationToken ct) =>
        new EfetivoDaEmpresa(contexto).ModulosAsync(empresaId, planoId, produto, ct);

    public async Task<IReadOnlyList<Guid>> EmpresasDoPlanoAsync(Guid planoId, CancellationToken ct) =>
        await contexto.Set<Licenca>().AsNoTracking()
            .Where(l => l.PlanoId == planoId && l.Status != StatusLicenca.Cancelada)
            .Select(l => l.EmpresaId).Distinct().OrderBy(e => e)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<string>> ModulosAsync(string produto, CancellationToken ct) =>
        await contexto.Set<Modulo>().AsNoTracking()
            .Where(m => m.Produto == produto).OrderBy(m => m.Ordem).Select(m => m.Codigo)
            .ToListAsync(ct).ConfigureAwait(false);
}

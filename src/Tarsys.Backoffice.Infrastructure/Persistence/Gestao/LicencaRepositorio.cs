using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Escrita do agregado Licenca pelo contexto da Gestao (entra na transação do command).</summary>
public sealed class LicencaRepositorio(GestaoDbContext contexto) : ILicencaRepositorio
{
    public Task<bool> EmpresaExisteAsync(Guid empresaId, CancellationToken ct) =>
        contexto.Set<Empresa>().AnyAsync(e => e.Id == empresaId, ct);

    public Task<ProdutoTarsys?> ObterProdutoAsync(string codigo, CancellationToken ct) =>
        contexto.Set<ProdutoTarsys>().AsNoTracking().SingleOrDefaultAsync(p => p.Codigo == codigo, ct);

    public Task<Licenca?> ObterAsync(Guid id, CancellationToken ct) =>
        contexto.Set<Licenca>().SingleOrDefaultAsync(l => l.Id == id, ct);

    public void Adicionar(Licenca licenca) => contexto.Set<Licenca>().Add(licenca);

    public void DefinirVersaoEsperada(Licenca licenca, uint versao) =>
        contexto.Entry(licenca).Property(l => l.Versao).OriginalValue = versao;
}

using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Escrita do catálogo de produtos pelo contexto da Gestao (entra na transação do command).</summary>
public sealed class ProdutoRepositorio(GestaoDbContext contexto) : IProdutoRepositorio
{
    public Task<ProdutoTarsys?> ObterParaEditarAsync(string codigo, CancellationToken ct) =>
        contexto.Set<ProdutoTarsys>().SingleOrDefaultAsync(p => p.Codigo == codigo, ct);

    public Task<bool> CodigoOuPrefixoExisteAsync(string codigo, string prefixo, CancellationToken ct) =>
        contexto.Set<ProdutoTarsys>().AsNoTracking().AnyAsync(p => p.Codigo == codigo || p.PrefixoModulo == prefixo, ct);

    public void Adicionar(ProdutoTarsys produto) => contexto.Set<ProdutoTarsys>().Add(produto);

    public Task<Modulo?> ObterModuloParaEditarAsync(string codigo, CancellationToken ct) =>
        contexto.Set<Modulo>().SingleOrDefaultAsync(m => m.Codigo == codigo, ct);

    public Task<bool> ModuloExisteAsync(string codigo, CancellationToken ct) =>
        contexto.Set<Modulo>().AsNoTracking().AnyAsync(m => m.Codigo == codigo, ct);

    public void AdicionarModulo(Modulo modulo) => contexto.Set<Modulo>().Add(modulo);
}

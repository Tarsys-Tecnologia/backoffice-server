using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Catálogo de produtos lido direto do banco, sem cache.</summary>
public sealed class CatalogoProdutos(GestaoDbContext contexto) : ICatalogoProdutos
{
    public async Task<ProdutoCatalogo?> ObterAsync(string codigo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        return await Projetar(contexto.Set<ProdutoTarsys>().AsNoTracking().Where(p => p.Codigo == codigo))
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ProdutoCatalogo>> ListarAsync(CancellationToken ct) =>
        await Projetar(contexto.Set<ProdutoTarsys>().AsNoTracking().OrderBy(p => p.Codigo))
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<ProdutoCatalogo?> DoModuloAsync(string modulo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(modulo);
        // Tabela minúscula: compara em memória, ordinal, sem depender da collation do banco.
        var licenciaveis = await Projetar(contexto.Set<ProdutoTarsys>().AsNoTracking().Where(p => p.Licenciavel))
            .ToListAsync(ct).ConfigureAwait(false);
        return licenciaveis.FirstOrDefault(p =>
            p.PrefixoModulo.Length > 0 && modulo.StartsWith(p.PrefixoModulo, StringComparison.Ordinal));
    }

    private static IQueryable<ProdutoCatalogo> Projetar(IQueryable<ProdutoTarsys> consulta) =>
        consulta.Select(p => new ProdutoCatalogo(p.Codigo, p.Nome, p.Licenciavel, p.PrefixoModulo,
            new SessaoProduto(
                EF.Property<int?>(p, "TokenAcessoMinutos"), EF.Property<int?>(p, "ColaboradorOciosoMinutos"), EF.Property<int?>(p, "ColaboradorMaximoHoras"),
                EF.Property<int?>(p, "PrivilegiadaOciosoMinutos"), EF.Property<int?>(p, "PrivilegiadaMaximoHoras"))));
}

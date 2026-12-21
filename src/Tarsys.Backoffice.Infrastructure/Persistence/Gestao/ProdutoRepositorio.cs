using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Escrita do catálogo de produtos pelo contexto da Gestao (entra na transação do command).</summary>
public sealed class ProdutoRepositorio(GestaoDbContext contexto) : IProdutoRepositorio
{
    public Task<ProdutoTarsys?> ObterParaEditarAsync(string codigo, CancellationToken ct) =>
        contexto.Set<ProdutoTarsys>().SingleOrDefaultAsync(p => p.Codigo == codigo, ct);

    public async Task<bool> CodigoOuPrefixoExisteAsync(string codigo, string prefixo, CancellationToken ct)
    {
        // Tabela pequena; comparar em memória evita o LIKE (com _ nos prefixos) e deixa a regra de sobreposição explícita.
        var existentes = await contexto.Set<ProdutoTarsys>().AsNoTracking().Select(p => new { p.Codigo, p.PrefixoModulo })
            .ToListAsync(ct).ConfigureAwait(false);
        return existentes.Any(p => p.Codigo == codigo
            || p.PrefixoModulo.StartsWith(prefixo, StringComparison.Ordinal)
            || prefixo.StartsWith(p.PrefixoModulo, StringComparison.Ordinal));
    }

    public void Adicionar(ProdutoTarsys produto) => contexto.Set<ProdutoTarsys>().Add(produto);
}

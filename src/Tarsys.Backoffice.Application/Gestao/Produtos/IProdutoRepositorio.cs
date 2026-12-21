using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Produtos;

/// <summary>Escrita do catálogo de produtos (porta; implementação na Infrastructure).</summary>
public interface IProdutoRepositorio
{
    /// <summary>O produto rastreado, para alteração.</summary>
    Task<ProdutoTarsys?> ObterParaEditarAsync(string codigo, CancellationToken ct);

    /// <summary>Código repetido, ou prefixo igual ou sobreposto (um começa com o outro) a um existente.</summary>
    Task<bool> CodigoOuPrefixoExisteAsync(string codigo, string prefixo, CancellationToken ct);

    void Adicionar(ProdutoTarsys produto);
}

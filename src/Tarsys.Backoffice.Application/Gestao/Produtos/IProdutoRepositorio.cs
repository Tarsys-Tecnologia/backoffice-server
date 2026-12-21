using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Produtos;

/// <summary>Escrita do catálogo de produtos (porta; implementação na Infrastructure).</summary>
public interface IProdutoRepositorio
{
    /// <summary>O produto rastreado, para alteração.</summary>
    Task<ProdutoTarsys?> ObterParaEditarAsync(string codigo, CancellationToken ct);

    /// <summary>Já existe um produto com este código ou com este prefixo de módulo.</summary>
    Task<bool> CodigoOuPrefixoExisteAsync(string codigo, string prefixo, CancellationToken ct);

    void Adicionar(ProdutoTarsys produto);

    /// <summary>O módulo rastreado, para alteração.</summary>
    Task<Modulo?> ObterModuloParaEditarAsync(string codigo, CancellationToken ct);

    Task<bool> ModuloExisteAsync(string codigo, CancellationToken ct);

    void AdicionarModulo(Modulo modulo);
}

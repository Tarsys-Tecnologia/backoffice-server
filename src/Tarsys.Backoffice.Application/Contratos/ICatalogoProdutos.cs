using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Contratos;

/// <summary>'Sessao' é o perfil de sessão do produto (campos nulos herdam o padrão do Sistema).</summary>
public sealed record ProdutoCatalogo(string Codigo, string Nome, bool Licenciavel, string PrefixoModulo, PerfilSessao? Sessao = null);

/// <summary>Catálogo de produtos Tarsys (sem cache: toda consulta vai ao banco).</summary>
public interface ICatalogoProdutos
{
    Task<ProdutoCatalogo?> ObterAsync(string codigo, CancellationToken ct);

    /// <summary>Todos os produtos, ordenados por código.</summary>
    Task<IReadOnlyList<ProdutoCatalogo>> ListarAsync(CancellationToken ct);

    /// <summary>Produto licenciável cujo prefixo começa o módulo; nulo para BACKOFFICE.* e desconhecidos.</summary>
    Task<ProdutoCatalogo?> DoModuloAsync(string modulo, CancellationToken ct);
}

public static class CatalogoProdutosExtensoes
{
    /// <summary>Existe e é licenciável (produto de cliente).</summary>
    public static async Task<bool> DeClienteAsync(this ICatalogoProdutos catalogo, string? codigo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        return !string.IsNullOrEmpty(codigo)
            && await catalogo.ObterAsync(codigo, ct).ConfigureAwait(false) is { Licenciavel: true };
    }

    /// <summary>Existe (inclui BACKOFFICE).</summary>
    public static async Task<bool> ExisteAsync(this ICatalogoProdutos catalogo, string? codigo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        return !string.IsNullOrEmpty(codigo) && await catalogo.ObterAsync(codigo, ct).ConfigureAwait(false) is not null;
    }
}

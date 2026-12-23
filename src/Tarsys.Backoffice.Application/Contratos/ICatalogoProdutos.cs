namespace Tarsys.Backoffice.Application.Contratos;

/// <summary>Perfil de sessão do produto no catálogo; campo nulo herda o padrão do Sistema (contrato do módulo Identidade, sem o tipo do domínio de Gestão).</summary>
public sealed record SessaoProduto(
    int? TokenAcessoMinutos,
    int? ColaboradorOciosoMinutos,
    int? ColaboradorMaximoHoras,
    int? PrivilegiadaOciosoMinutos,
    int? PrivilegiadaMaximoHoras)
{
    public static readonly SessaoProduto Vazio = new(null, null, null, null, null);
}

/// <summary>'Sessao' é o perfil de sessão do produto (nulo = sem perfil).</summary>
public sealed record ProdutoCatalogo(string Codigo, string Nome, bool Licenciavel, string PrefixoModulo, SessaoProduto? Sessao = null);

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

using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.UnitTests.Application.Gestao;

/// <summary>Catálogo em memória com o seed (BACKOFFICE, CRM, TARSYSBOT) para os testes dos casos de uso.</summary>
internal sealed class CatalogoDeTeste : ICatalogoProdutos
{
    private static readonly ProdutoCatalogo[] _produtos =
    [
        new("BACKOFFICE", "Backoffice", false, "BACKOFFICE."),
        new("CRM", "Tarsys CRM", true, "CRM."),
        new("TARSYSBOT", "TarsysBot", true, "BOT."),
        new("CAMPO", "Campo", true, "CAMPO.", new PerfilSessao(null, 10080, 720, null, null)),
    ];

    public Task<ProdutoCatalogo?> ObterAsync(string codigo, CancellationToken ct) =>
        Task.FromResult(_produtos.FirstOrDefault(p => p.Codigo == codigo));

    public Task<IReadOnlyList<ProdutoCatalogo>> ListarAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ProdutoCatalogo>>(_produtos);

    public Task<ProdutoCatalogo?> DoModuloAsync(string modulo, CancellationToken ct) =>
        Task.FromResult(_produtos.FirstOrDefault(p => p.Licenciavel && modulo.StartsWith(p.PrefixoModulo, StringComparison.Ordinal)));
}

using Tarsys.Backoffice.Application.Identidade.Features.Oidc;

namespace Tarsys.Backoffice.Api.Seguranca.Oidc;

/// <summary>Lê o <c>Produto</c> de cada cliente da seção <c>Oidc:Clientes</c> uma vez, na criação (singleton).</summary>
public sealed class ClientesProdutoConfigurados : IClientesProduto
{
    private readonly Dictionary<string, (bool Confidencial, string Produto)> _clientes;

    public ClientesProdutoConfigurados(IConfiguration configuracao) =>
        _clientes = CadastroClientesOidc.Lidos(configuracao)
            .Where(c => !string.IsNullOrWhiteSpace(c.Opcoes.Produto))
            .ToDictionary(c => c.Id, c => (c.Opcoes.Confidencial, c.Opcoes.Produto!), StringComparer.Ordinal);

    public string? ProdutoDoFront(string clienteId) =>
        _clientes.TryGetValue(clienteId, out var c) && !c.Confidencial ? c.Produto : null;

    public string? ProdutoDoServico(string clienteId) =>
        _clientes.TryGetValue(clienteId, out var c) && c.Confidencial ? c.Produto : null;
}

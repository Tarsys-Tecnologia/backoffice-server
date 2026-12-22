namespace Tarsys.Backoffice.Application.Identidade.Features.Oidc;

/// <summary>Produto que cada cliente OIDC declara na configuração (<c>Oidc:Clientes:&lt;id&gt;:Produto</c>).</summary>
public interface IClientesProduto
{
    /// <summary>Produto do front público (authorize/refresh); nulo se o cliente não declara produto.</summary>
    string? ProdutoDoFront(string clienteId);

    /// <summary>Produto do cliente de serviço (confidencial, client credentials); nulo se não é serviço.</summary>
    string? ProdutoDoServico(string clienteId);
}

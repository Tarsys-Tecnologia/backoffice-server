using Tarsys.Backoffice.Application.Identidade.Features.Oidc;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>Clientes OIDC dos testes: os fronts e serviços do CRM e do Bot (o <c>Produto</c> que a configuração declara).</summary>
internal sealed class ClientesDeTeste : IClientesProduto
{
    public string? ProdutoDoFront(string clienteId) => clienteId switch
    {
        "crm-web" => "CRM",
        "bot-web" => "TARSYSBOT",
        "campo-web" => "CAMPO",
        _ => null,
    };

    public string? ProdutoDoServico(string clienteId) => clienteId switch
    {
        "crm-api" => "CRM",
        "bot-api" => "TARSYSBOT",
        _ => null,
    };
}

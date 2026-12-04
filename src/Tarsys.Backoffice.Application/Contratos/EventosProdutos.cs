namespace Tarsys.Backoffice.Application.Contratos;

/// <summary>
/// Eventos do Backoffice para os produtos (spec 004, <c>docs/contratos/eventos/</c>). O destino de cada evento é o código
/// do produto (<c>CRM</c>, <c>TARSYSBOT</c>; research R1). Fica fora dos módulos: Gestao e Identidade emitem.
/// </summary>
public static class EventosProdutos
{
    public const string TenantProvisionado = "TenantProvisionado";
    public const int VersaoTenantProvisionado = 2;

    public const string ConfiguracaoTenantAlterada = "ConfiguracaoTenantAlterada";
    public const int VersaoConfiguracaoTenantAlterada = 1;

    public const string AcessoRevogado = "AcessoRevogado";
    public const int VersaoAcessoRevogado = 1;

    /// <summary>Produtos de cliente que recebem eventos (o Backoffice não recebe).</summary>
    public static readonly IReadOnlyList<string> ProdutosDeCliente = ["CRM", "TARSYSBOT"];
}

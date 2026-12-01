namespace Tarsys.Backoffice.Domain.Gestao.Licencas;

/// <summary>Produto da Tarsys (catálogo, seed). <see cref="Licenciavel"/> é falso só para o Backoffice (FR-011).</summary>
public sealed class ProdutoTarsys
{
    public const string Backoffice = "BACKOFFICE";
    public const string Crm = "CRM";
    public const string TarsysBot = "TARSYSBOT";

    private ProdutoTarsys()
    {
    }

    public ProdutoTarsys(string codigo, string nome, bool licenciavel) =>
        (Codigo, Nome, Licenciavel) = (codigo, nome, licenciavel);

    public string Codigo { get; private set; } = string.Empty;
    public string Nome { get; private set; } = string.Empty;
    public bool Licenciavel { get; private set; }
}

namespace Tarsys.Backoffice.Domain.Gestao.Licencas;

/// <summary>
/// Módulo de um produto (catálogo fixo da migração, spec 004 research R5). Até existir o catálogo de planos, toda
/// licença do produto liga todos os módulos dele (spec 004, FR-006).
/// </summary>
public sealed class Modulo
{
    private Modulo()
    {
    }

    public Modulo(string codigo, string produto, string nome, int ordem) =>
        (Codigo, Produto, Nome, Ordem) = (codigo, produto, nome, ordem);

    public string Codigo { get; private set; } = string.Empty;
    public string Produto { get; private set; } = string.Empty;
    public string Nome { get; private set; } = string.Empty;
    public int Ordem { get; private set; }
}

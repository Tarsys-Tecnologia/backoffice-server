using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Gestao.Licencas;

/// <summary>
/// Módulo de um produto. Até existir o catálogo de planos, toda licença do produto liga todos os módulos dele
/// (spec 004, FR-006). Código e produto nunca mudam depois de criados.
/// </summary>
public sealed class Modulo
{
    private Modulo()
    {
    }

    /// <summary>Só para o seed; módulos novos nascem por <see cref="Criar"/>.</summary>
    public Modulo(string codigo, string produto, string nome, int ordem) =>
        (Codigo, Produto, Nome, Ordem) = (codigo, produto, nome, ordem);

    public string Codigo { get; private set; } = string.Empty;
    public string Produto { get; private set; } = string.Empty;
    public string Nome { get; private set; } = string.Empty;
    public int Ordem { get; private set; }

    public static Result<Modulo> Criar(ProdutoTarsys produto, string codigo, string nome, int ordem)
    {
        ArgumentNullException.ThrowIfNull(produto);
        if (!produto.Licenciavel)
        {
            return new Error(Error.Codigos.RegraNegocio, "Produto sem licença não tem módulos.");
        }

        var erros = new Dictionary<string, string[]>();
        if (codigo is null || !codigo.StartsWith(produto.PrefixoModulo, StringComparison.Ordinal)
            || codigo.Length == produto.PrefixoModulo.Length || codigo.Length > 50
            || codigo.Any(c => !(char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c is '_' or '.')))

        {
            erros["codigo"] = [$"O código deve começar com {produto.PrefixoModulo}, ter algo depois dele e usar só maiúsculas, números, _ e ponto."];
        }
        Validar(nome, ordem, erros);

        return erros.Count > 0
            ? Error.Validacao(erros)
            : Result<Modulo>.Success(new Modulo(codigo!, produto.Codigo, nome.Trim(), ordem));
    }

    public Result<Unit> Editar(string nome, int ordem)
    {
        var erros = new Dictionary<string, string[]>();
        Validar(nome, ordem, erros);
        if (erros.Count > 0)
        {
            return Error.Validacao(erros);
        }

        (Nome, Ordem) = (nome.Trim(), ordem);
        return Result<Unit>.Success(Unit.Value);
    }

    private static void Validar(string? nome, int ordem, Dictionary<string, string[]> erros)
    {
        var erroNome = ProdutoTarsys.ValidarNome(nome);
        if (erroNome is not null)
        {
            erros["nome"] = [erroNome];
        }
        if (ordem < 1)
        {
            erros["ordem"] = ["A ordem deve ser 1 ou maior."];
        }
    }
}

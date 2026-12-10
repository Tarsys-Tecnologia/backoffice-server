using System.Text.RegularExpressions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Domain.Gestao.Planos;

public enum SituacaoPlano
{
    Ativo,
    Arquivado,
}

/// <summary>Módulo incluído num plano (tabela <c>gestao.PlanoModulo</c>).</summary>
public sealed class PlanoModulo
{
    private PlanoModulo()
    {
    }

    internal PlanoModulo(Guid planoId, string modulo) => (PlanoId, Modulo) = (planoId, modulo);

    public Guid PlanoId { get; private set; }
    public string Modulo { get; private set; } = string.Empty;
}

/// <summary>
/// Plano de um produto (spec 007, research R1): módulos incluídos e limites padrão. Preço e faixas comerciais ficam na
/// 008. Código e produto nunca mudam; editar vale na hora para todas as licenças do plano (Q3).
/// </summary>
public sealed partial class Plano : Entity
{
    private readonly List<PlanoModulo> _modulos = [];

    private Plano()
    {
    }

    public string Produto { get; private set; } = string.Empty;
    public string Codigo { get; private set; } = string.Empty;
    public string Nome { get; private set; } = string.Empty;
    public string? Descricao { get; private set; }
    public SituacaoPlano Situacao { get; private set; }

    /// <summary>Preço mensal em centavos (spec 008, R1); nulo = sem preço, as licenças do plano não geram fatura.</summary>
    public long? PrecoMensal { get; private set; }

    /// <summary>Limites padrão (catálogo fixo), em ordem ordinal.</summary>
    public SortedDictionary<string, int> Limites { get; private set; } = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Modulos => [.. _modulos.Select(m => m.Modulo).Order(StringComparer.Ordinal)];
    public DateTimeOffset CriadoEm { get; private set; }
    public DateTimeOffset AlteradoEm { get; private set; }

    /// <summary>Token de concorrência otimista (no Postgres, a coluna de sistema <c>xmin</c>).</summary>
    public uint Versao { get; private set; }

    /// <summary>Define ou remove o preço mensal (spec 008, FR-001); vale para a próxima fatura de cada licença.</summary>
    public Result<Unit> DefinirPreco(long? centavos, DateTimeOffset agora)
    {
        if (centavos < 0)
        {
            return Erros.Campo("precoMensal", "O preço não pode ser negativo.");
        }

        (PrecoMensal, AlteradoEm) = (centavos, agora);
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Cria o plano Ativo; <c>modulosDoProduto</c> é o catálogo do produto, para conferir os escolhidos.</summary>
    public static Result<Plano> Criar(ProdutoTarsys produto, string codigo, string nome, string? descricao,
        IReadOnlyCollection<string> modulos, IReadOnlyCollection<string> modulosDoProduto, IReadOnlyDictionary<string, int>? limites,
        DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(produto);
        if (!produto.Licenciavel)
        {
            return new Error(Error.Codigos.RegraNegocio, $"O produto {produto.Codigo} não é vendido; não tem plano.");
        }

        var erros = new Dictionary<string, string[]>();
        if (codigo is null || !PadraoCodigo().IsMatch(codigo))
        {
            erros["codigo"] = ["Use de 2 a 50 caracteres: letras maiúsculas, dígitos e _, começando por letra."];
        }

        if (Validar(produto.Codigo, nome, descricao, modulos, modulosDoProduto, limites, erros) is { } erro)
        {
            return erro;
        }

        var plano = new Plano
        {
            Produto = produto.Codigo,
            Codigo = codigo!,
            Nome = nome.Trim(),
            Descricao = Limpar(descricao),
            Situacao = SituacaoPlano.Ativo,
            Limites = CatalogoLimites.Normalizar(limites),
            CriadoEm = agora,
            AlteradoEm = agora,
        };
        plano.TrocarModulos(modulos);
        return Result<Plano>.Success(plano);
    }

    /// <summary>Edita nome, descrição, módulos e limites. Devolve se o que vai na configuração (módulos, limites) mudou.</summary>
    public Result<bool> Editar(string nome, string? descricao, IReadOnlyCollection<string> modulos, IReadOnlyCollection<string> modulosDoProduto,
        IReadOnlyDictionary<string, int>? limites, DateTimeOffset agora)
    {
        if (Validar(Produto, nome, descricao, modulos, modulosDoProduto, limites, []) is { } erro)
        {
            return erro;
        }

        var novosLimites = CatalogoLimites.Normalizar(limites);
        var mudou = !CatalogoLimites.Iguais(Limites, novosLimites)
                    || !Modulos.SequenceEqual(modulos.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        (Nome, Descricao, Limites, AlteradoEm) = (nome.Trim(), Limpar(descricao), novosLimites, agora);
        TrocarModulos(modulos);
        return Result<bool>.Success(mudou);
    }

    public Result<Unit> Arquivar(DateTimeOffset agora) => Mudar(SituacaoPlano.Arquivado, "arquivado", agora);

    public Result<Unit> Reativar(DateTimeOffset agora) => Mudar(SituacaoPlano.Ativo, "ativo", agora);

    private Result<Unit> Mudar(SituacaoPlano nova, string nome, DateTimeOffset agora)
    {
        if (Situacao == nova)
        {
            return new Error(Error.Codigos.Conflito, $"O plano {Codigo} já está {nome}.");
        }

        (Situacao, AlteradoEm) = (nova, agora);
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Troca só a diferença, para o EF não remover e incluir a mesma chave no mesmo SaveChanges.</summary>
    private void TrocarModulos(IReadOnlyCollection<string> modulos)
    {
        var novos = modulos.ToHashSet(StringComparer.Ordinal);
        _modulos.RemoveAll(m => !novos.Contains(m.Modulo));
        foreach (var modulo in novos.Where(n => _modulos.All(m => m.Modulo != n)).Order(StringComparer.Ordinal))
        {
            _modulos.Add(new PlanoModulo(Id, modulo));
        }
    }

    private static Error? Validar(string produto, string nome, string? descricao, IReadOnlyCollection<string> modulos,
        IReadOnlyCollection<string> modulosDoProduto, IReadOnlyDictionary<string, int>? limites, Dictionary<string, string[]> erros)
    {
        ArgumentNullException.ThrowIfNull(modulos);
        ArgumentNullException.ThrowIfNull(modulosDoProduto);
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length > 100)
        {
            erros["nome"] = ["Informe o nome (até 100 caracteres)."];
        }

        if (descricao is { Length: > 500 })
        {
            erros["descricao"] = ["A descrição tem até 500 caracteres."];
        }

        var core = $"{PrefixoModulo(produto)}CORE";
        if (modulos.Any(m => !modulosDoProduto.Contains(m, StringComparer.Ordinal)))
        {
            erros["modulos"] = [$"Use só módulos do {produto}: {string.Join(", ", modulosDoProduto)}."];
        }
        else if (!modulos.Contains(core, StringComparer.Ordinal))
        {
            erros["modulos"] = [$"Todo plano inclui o {core}."];
        }

        if (CatalogoLimites.Validar(limites, "limites") is { } limitesInvalidos)
        {
            foreach (var (campo, mensagens) in limitesInvalidos.Campos)
            {
                erros[campo] = mensagens;
            }
        }

        return erros.Count == 0 ? null : Error.Validacao(erros);
    }

    /// <summary>Prefixo dos módulos do produto (<c>CRM.</c> ou <c>BOT.</c>, catálogo da 004).</summary>
    public static string PrefixoModulo(string produto) => produto == ProdutoTarsys.Crm ? "CRM." : "BOT.";

    private static string? Limpar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex PadraoCodigo();
}

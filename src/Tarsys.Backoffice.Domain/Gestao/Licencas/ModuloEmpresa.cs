using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Gestao.Licencas;

/// <summary>
/// Exceção de módulo de uma empresa, por cima do plano (spec 007, FR-011, research R5): liga um módulo fora do plano ou
/// desliga um do plano. Uma por empresa e módulo. O <c>*.CORE</c> nunca é desligado.
/// </summary>
public sealed class ModuloEmpresa : Entity
{
    private ModuloEmpresa()
    {
    }

    public Guid EmpresaId { get; private set; }
    public string Modulo { get; private set; } = string.Empty;
    public bool Ligado { get; private set; }
    public DateTimeOffset AlteradoEm { get; private set; }

    public static Result<ModuloEmpresa> Definir(Guid empresaId, string modulo, bool ligado, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modulo);
        return Recusa(modulo, ligado) is { } erro
            ? erro
            : Result<ModuloEmpresa>.Success(new ModuloEmpresa { EmpresaId = empresaId, Modulo = modulo, Ligado = ligado, AlteradoEm = agora });
    }

    public Result<Unit> Alterar(bool ligado, DateTimeOffset agora)
    {
        if (Recusa(Modulo, ligado) is { } erro)
        {
            return erro;
        }

        (Ligado, AlteradoEm) = (ligado, agora);
        return Result<Unit>.Success(Unit.Value);
    }

    private static Error? Recusa(string modulo, bool ligado) =>
        !ligado && modulo.EndsWith(".CORE", StringComparison.Ordinal)
            ? new Error(Error.Codigos.RegraNegocio, $"O {modulo} é o núcleo do produto e não pode ser desligado.")
            : null;
}

/// <summary>Módulos efetivos de uma empresa num produto (spec 007, FR-012).</summary>
public static class ModulosEfetivos
{
    /// <summary><c>(plano ∪ ligados) − desligados</c>, em ordem ordinal (a mesma da configuração da 004).</summary>
    public static IReadOnlyList<string> Calcular(IEnumerable<string> doPlano, IEnumerable<(string Modulo, bool Ligado)> excecoes)
    {
        ArgumentNullException.ThrowIfNull(doPlano);
        ArgumentNullException.ThrowIfNull(excecoes);
        var efetivos = doPlano.ToHashSet(StringComparer.Ordinal);
        foreach (var (modulo, ligado) in excecoes)
        {
            if (ligado)
            {
                efetivos.Add(modulo);
            }
            else
            {
                efetivos.Remove(modulo);
            }
        }

        return [.. efetivos.Order(StringComparer.Ordinal)];
    }
}

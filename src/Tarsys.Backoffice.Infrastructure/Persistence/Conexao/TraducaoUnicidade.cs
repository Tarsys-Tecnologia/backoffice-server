using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Conexao;

/// <summary>
/// Traduz a violação de um índice único (Postgres 23505) para o erro do catálogo, pelo nome do índice
/// (research R2 da spec 002). Índice sem registro continua como exceção (500): é bug, não regra.
/// </summary>
public sealed class TraducaoUnicidade(IEnumerable<TraducaoUnicidade.Registro> registros)
{
    private readonly Dictionary<string, Error> _erros =
        registros.ToDictionary(r => r.Indice, r => r.Erro, StringComparer.Ordinal);

    public Error? Traduzir(string? indice) => indice is not null && _erros.TryGetValue(indice, out var erro) ? erro : null;

    /// <summary>Um índice único e o erro que ele representa.</summary>
    public sealed record Registro(string Indice, Error Erro);
}

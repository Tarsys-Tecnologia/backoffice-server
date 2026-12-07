using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Conexao;

/// <summary>
/// `pg_advisory_xact_lock` na conexão e na transação do command (spec 007, R8): a Gestao e a Identidade usam a mesma conexão
/// (001, `UnidadeDeTrabalho`), então a trava vale até o commit ou o rollback de quem pediu.
/// </summary>
public sealed class TravaLimites(GestaoDbContext contexto) : ITravaLimites
{
    public async Task TravarAsync(IEnumerable<string> chaves, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(chaves);
        foreach (var chave in chaves.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", ct)
                .ConfigureAwait(false);
        }
    }
}

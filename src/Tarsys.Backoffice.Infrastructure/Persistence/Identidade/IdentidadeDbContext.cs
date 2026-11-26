using Microsoft.EntityFrameworkCore;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>Contexto do módulo Identidade (schema <c>identidade</c>). Vazio na 001; as tabelas entram na 003.</summary>
public sealed class IdentidadeDbContext(DbContextOptions<IdentidadeDbContext> options) : ContextoDeModulo(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Esquemas.Identidade);
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentidadeDbContext).Assembly,
            t => t.Namespace?.StartsWith(typeof(IdentidadeDbContext).Namespace!, StringComparison.Ordinal) == true);
    }
}

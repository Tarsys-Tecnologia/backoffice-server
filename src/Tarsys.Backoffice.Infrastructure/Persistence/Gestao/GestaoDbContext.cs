using Microsoft.EntityFrameworkCore;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Contexto do módulo Gestao (schema <c>gestao</c>).</summary>
public sealed class GestaoDbContext(DbContextOptions<GestaoDbContext> options) : ContextoDeModulo(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Esquemas.Gestao);
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(GestaoDbContext).Assembly,
            t => t.Namespace?.StartsWith(typeof(GestaoDbContext).Namespace!, StringComparison.Ordinal) == true);
    }
}

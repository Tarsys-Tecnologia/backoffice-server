using Microsoft.EntityFrameworkCore;
using OpenIddict.EntityFrameworkCore.Models;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>Contexto do módulo Identidade (schema <c>identidade</c>), com as tabelas do OpenIddict (research R3 da spec 003).</summary>
public sealed class IdentidadeDbContext(DbContextOptions<IdentidadeDbContext> options) : ContextoDeModulo(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Esquemas.Identidade);
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentidadeDbContext).Assembly,
            t => t.Namespace?.StartsWith(typeof(IdentidadeDbContext).Namespace!, StringComparison.Ordinal) == true);

        modelBuilder.UseOpenIddict<Guid>();
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreApplication<Guid>>().ToTable("OidcAplicacao");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreAuthorization<Guid>>().ToTable("OidcAutorizacao");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreScope<Guid>>().ToTable("OidcEscopo");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreToken<Guid>>().ToTable("OidcToken");
    }
}

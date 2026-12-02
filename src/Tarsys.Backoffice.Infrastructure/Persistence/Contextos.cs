using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Infrastructure.Persistence.Comum;
using Tarsys.Backoffice.Infrastructure.Persistence.Comum.Configurations;

namespace Tarsys.Backoffice.Infrastructure.Persistence;

public static class Esquemas
{
    public const string Identidade = "identidade";
    public const string Gestao = "gestao";
    public const string Comum = "comum";
}

/// <summary>
/// Base dos contextos de módulo: mapeia <c>comum.Auditoria</c> e <c>comum.OutboxMensagem</c> sem migração,
/// para que auditoria e outbox entrem no mesmo SaveChanges do caso de uso (research R3).
/// </summary>
public abstract class ContextoDeModulo(DbContextOptions options) : DbContext(options)
{
    public DbSet<RegistroAuditoria> Auditoria => Set<RegistroAuditoria>();

    public DbSet<OutboxMensagem> Outbox => Set<OutboxMensagem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfiguration(new RegistroAuditoriaConfiguration());
        modelBuilder.ApplyConfiguration(new OutboxMensagemConfiguration());
        modelBuilder.Entity<RegistroAuditoria>().ToTable(t => t.ExcludeFromMigrations());
        modelBuilder.Entity<OutboxMensagem>().ToTable(t => t.ExcludeFromMigrations());
    }
}

/// <summary>Dono das tabelas do schema <c>comum</c> e das migrações delas.</summary>
public sealed class ComumDbContext(DbContextOptions<ComumDbContext> options) : DbContext(options)
{
    public DbSet<RegistroAuditoria> Auditoria => Set<RegistroAuditoria>();

    public DbSet<OutboxMensagem> Outbox => Set<OutboxMensagem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Esquemas.Comum);
        modelBuilder.ApplyConfiguration(new RegistroAuditoriaConfiguration());
        modelBuilder.ApplyConfiguration(new OutboxMensagemConfiguration());
        modelBuilder.ApplyConfiguration(new ChaveDataProtectionConfiguration());
    }
}

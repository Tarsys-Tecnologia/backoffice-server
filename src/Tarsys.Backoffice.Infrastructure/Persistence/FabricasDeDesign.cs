using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;
using Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

namespace Tarsys.Backoffice.Infrastructure.Persistence;

/// <summary>
/// Fábricas usadas só pelo <c>dotnet ef</c> para gerar migrações. A conexão vem da variável
/// <c>BACKOFFICE_DESIGN_CONNECTION</c> (gerar migração não precisa de banco no ar).
/// </summary>
internal static class Design
{
    internal static DbContextOptions<T> Opcoes<T>(string esquema) where T : DbContext =>
        new DbContextOptionsBuilder<T>()
            .UseNpgsql(
                Environment.GetEnvironmentVariable("BACKOFFICE_DESIGN_CONNECTION")
                ?? "Host=localhost;Port=5433;Database=tarsys_backoffice",
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", esquema))
            .Options;
}

internal sealed class ComumDbContextFactory : IDesignTimeDbContextFactory<ComumDbContext>
{
    public ComumDbContext CreateDbContext(string[] args) => new(Design.Opcoes<ComumDbContext>(Esquemas.Comum));
}

internal sealed class GestaoDbContextFactory : IDesignTimeDbContextFactory<GestaoDbContext>
{
    public GestaoDbContext CreateDbContext(string[] args) => new(Design.Opcoes<GestaoDbContext>(Esquemas.Gestao));
}

internal sealed class IdentidadeDbContextFactory : IDesignTimeDbContextFactory<IdentidadeDbContext>
{
    public IdentidadeDbContext CreateDbContext(string[] args) =>
        new(Design.Opcoes<IdentidadeDbContext>(Esquemas.Identidade));
}

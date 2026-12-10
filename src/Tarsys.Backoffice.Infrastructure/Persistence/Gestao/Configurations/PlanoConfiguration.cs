using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Configurations;

/// <summary>Mapa de limites em <c>jsonb</c> (spec 007, research R1, R2), sempre em ordem ordinal.</summary>
internal static class ConversaoLimites
{
    internal static PropertyBuilder<SortedDictionary<string, int>> ComoJsonb(this PropertyBuilder<SortedDictionary<string, int>> propriedade) =>
        propriedade
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb")
            .IsRequired()
            .HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                v => new SortedDictionary<string, int>(
                    JsonSerializer.Deserialize<Dictionary<string, int>>(v, (JsonSerializerOptions?)null) ?? new Dictionary<string, int>(),
                    StringComparer.Ordinal),
                new ValueComparer<SortedDictionary<string, int>>(
                    (a, b) => a!.Count == b!.Count && a.All(p => b.ContainsKey(p.Key) && b[p.Key] == p.Value),
                    v => v.Aggregate(0, (h, p) => HashCode.Combine(h, p.Key, p.Value)),
                    v => new SortedDictionary<string, int>(v, StringComparer.Ordinal)));
}

/// <summary>Mapeamento de <c>gestao.Plano</c> e <c>gestao.PlanoModulo</c> (spec 007, data-model).</summary>
public sealed class PlanoConfiguration : IEntityTypeConfiguration<Plano>
{
    /// <summary>Índice único do código no produto, traduzido para <c>CONFLITO</c>.</summary>
    public const string IndiceCodigo = "IX_Plano_Produto_Codigo";

    public void Configure(EntityTypeBuilder<Plano> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("Plano", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Produto).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Codigo).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Descricao).HasMaxLength(500);
        builder.Property(x => x.Situacao).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.Limites).ComoJsonb();
        builder.Property(x => x.PrecoMensal); // centavos, spec 008 (R1)
        builder.Property(x => x.CriadoEm).IsRequired();
        builder.Property(x => x.AlteradoEm).IsRequired();
        builder.Property(x => x.Versao).IsRowVersion();
        builder.Ignore(x => x.Modulos);
        builder.HasOne<ProdutoTarsys>().WithMany().HasForeignKey(x => x.Produto).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany<PlanoModulo>("_modulos").WithOne().HasForeignKey(x => x.PlanoId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation("_modulos").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(x => new { x.Produto, x.Codigo }).IsUnique().HasDatabaseName(IndiceCodigo);
        builder.HasIndex(x => new { x.Produto, x.Situacao });
    }
}

public sealed class PlanoModuloConfiguration : IEntityTypeConfiguration<PlanoModulo>
{
    public void Configure(EntityTypeBuilder<PlanoModulo> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("PlanoModulo", Esquemas.Gestao);
        builder.HasKey(x => new { x.PlanoId, x.Modulo });
        builder.Property(x => x.Modulo).HasMaxLength(40);
        builder.HasOne<Modulo>().WithMany().HasForeignKey(x => x.Modulo).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Mapeamento de <c>gestao.ModuloEmpresa</c> (spec 007, research R5).</summary>
public sealed class ModuloEmpresaConfiguration : IEntityTypeConfiguration<ModuloEmpresa>
{
    public void Configure(EntityTypeBuilder<ModuloEmpresa> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("ModuloEmpresa", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Modulo).HasMaxLength(40).IsRequired();
        builder.Property(x => x.AlteradoEm).IsRequired();
        builder.HasOne<Domain.Gestao.Empresas.Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Modulo>().WithMany().HasForeignKey(x => x.Modulo).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.EmpresaId, x.Modulo }).IsUnique();
    }
}

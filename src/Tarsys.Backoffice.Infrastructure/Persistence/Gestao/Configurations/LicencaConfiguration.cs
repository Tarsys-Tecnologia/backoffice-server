using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Configurations;

/// <summary>Mapeamento de <c>gestao.Licenca</c> (data-model.md da spec 002).</summary>
public sealed class LicencaConfiguration : IEntityTypeConfiguration<Licenca>
{
    /// <summary>Uma licença não cancelada por empresa e produto (FR-009, research R3).</summary>
    public const string IndiceVigente = "IX_Licenca_Vigente";

    public void Configure(EntityTypeBuilder<Licenca> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("Licenca", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Produto).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Plano).HasMaxLength(100).IsRequired();
        builder.Property(x => x.LimitesSobrescritos).ComoJsonb();
        builder.HasOne<Plano>().WithMany().HasForeignKey(x => x.PlanoId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.ValidaDe).IsRequired();
        builder.Property(x => x.CriadaEm).IsRequired();
        builder.Property(x => x.AlteradaEm).IsRequired();
        builder.Property(x => x.Versao).IsRowVersion(); // xmin (research R4)
        builder.Property(x => x.Isenta).IsRequired().HasDefaultValue(false); // spec 008, R3
        builder.Property(x => x.MotivoIsencao).HasMaxLength(200);
        builder.Property(x => x.MotivoSuspensao).HasMaxLength(20).HasConversion<string>();
        builder.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProdutoTarsys>().WithMany().HasForeignKey(x => x.Produto).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.EmpresaId, x.Produto }).IsUnique()
            .HasFilter($"\"Status\" <> '{nameof(StatusLicenca.Cancelada)}'")
            .HasDatabaseName(IndiceVigente);
    }
}

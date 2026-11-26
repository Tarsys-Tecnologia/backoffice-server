using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Comum.Configurations;

/// <summary>Mapeamento de <c>comum.Auditoria</c> (data-model.md). Usado pelo ComumDbContext e, sem migração, pelos módulos.</summary>
public sealed class RegistroAuditoriaConfiguration : IEntityTypeConfiguration<RegistroAuditoria>
{
    public void Configure(EntityTypeBuilder<RegistroAuditoria> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("Auditoria", Esquemas.Comum);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.OcorreuEm).IsRequired();
        builder.Property(x => x.UsuarioNome).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Ator).HasColumnType("jsonb");
        builder.Property(x => x.Entidade).HasMaxLength(150).IsRequired();
        builder.Property(x => x.EntidadeId).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Acao).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Antes).HasColumnType("jsonb");
        builder.Property(x => x.Depois).HasColumnType("jsonb");
        builder.Property(x => x.CorrelationId).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => new { x.Entidade, x.EntidadeId, x.OcorreuEm });
        builder.HasIndex(x => new { x.EmpresaId, x.OcorreuEm });
        builder.HasIndex(x => x.OcorreuEm);
    }
}

/// <summary>Mapeamento de <c>comum.OutboxMensagem</c> (data-model.md).</summary>
public sealed class OutboxMensagemConfiguration : IEntityTypeConfiguration<OutboxMensagem>
{
    public void Configure(EntityTypeBuilder<OutboxMensagem> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("OutboxMensagem", Esquemas.Comum);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Tipo).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Destino).HasMaxLength(50).IsRequired();
        builder.Property(x => x.EventType).HasMaxLength(100);
        builder.Property(x => x.Conteudo).IsRequired();
        builder.Property(x => x.CorrelationId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.CriadoEm).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Tentativas).HasDefaultValue(0);
        builder.Property(x => x.ProximaTentativaEm).IsRequired();
        builder.Property(x => x.BloqueadoPor).HasMaxLength(100);
        builder.Property(x => x.UltimoErro).HasMaxLength(1000);
        builder.HasIndex(x => x.ProximaTentativaEm)
            .HasDatabaseName("IX_OutboxMensagem_Fila")
            .HasFilter($"\"Status\" = '{StatusOutbox.Pendente}'");
        builder.HasIndex(x => new { x.Status, x.ProcessadoEm });
    }
}

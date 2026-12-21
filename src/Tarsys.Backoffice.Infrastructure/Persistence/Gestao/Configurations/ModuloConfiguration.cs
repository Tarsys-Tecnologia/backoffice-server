using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Configurations;

/// <summary>Mapeamento e seed de <c>gestao.Modulo</c> (spec 004, data-model.md, research R5).</summary>
public sealed class ModuloConfiguration : IEntityTypeConfiguration<Modulo>
{
    public const string IndiceCodigo = "PK_Modulo";
    public const string IndiceOrdem = "IX_Modulo_Produto_Ordem";

    public void Configure(EntityTypeBuilder<Modulo> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("Modulo", Esquemas.Gestao);
        builder.HasKey(x => x.Codigo);
        builder.Property(x => x.Codigo).HasMaxLength(50);
        builder.Property(x => x.Produto).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        builder.HasOne<ProdutoTarsys>().WithMany().HasForeignKey(x => x.Produto).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.Produto, x.Ordem }).IsUnique().HasDatabaseName(IndiceOrdem);
        builder.HasData(
            new Modulo("CRM.CORE", ProdutoTarsys.Crm, "Núcleo", 1),
            new Modulo("CRM.VENDA_RAPIDA", ProdutoTarsys.Crm, "Venda rápida", 2),
            new Modulo("CRM.IMPORTACAO", ProdutoTarsys.Crm, "Importação", 3),
            new Modulo("CRM.FUNIL", ProdutoTarsys.Crm, "Funil", 4),
            new Modulo("CRM.INTERACOES", ProdutoTarsys.Crm, "Interações", 5),
            new Modulo("BOT.CORE", ProdutoTarsys.TarsysBot, "Núcleo", 1),
            new Modulo("BOT.ATENDIMENTO", ProdutoTarsys.TarsysBot, "Atendimento", 2),
            new Modulo("BOT.AUTOMACOES", ProdutoTarsys.TarsysBot, "Automações", 3),
            new Modulo("BOT.CAMPANHAS", ProdutoTarsys.TarsysBot, "Campanhas", 4),
            new Modulo("BOT.FLUXOS", ProdutoTarsys.TarsysBot, "Fluxos", 5));
    }
}

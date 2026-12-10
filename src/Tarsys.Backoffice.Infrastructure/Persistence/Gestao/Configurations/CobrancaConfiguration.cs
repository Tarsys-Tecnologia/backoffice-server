using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Configurations;

/// <summary>Mapeamento de <c>gestao.PrecoExtra</c> (spec 008, data-model).</summary>
public sealed class PrecoExtraConfiguration : IEntityTypeConfiguration<PrecoExtra>
{
    /// <summary>Um preço por produto, tipo e item; dois catálogos gravados juntos viram CONFLITO.</summary>
    public const string IndiceItem = "IX_PrecoExtra_Produto_Tipo_Item";

    public void Configure(EntityTypeBuilder<PrecoExtra> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("PrecoExtra", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Produto).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Tipo).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.Item).HasMaxLength(40).IsRequired();
        builder.Property(x => x.PrecoUnitario).IsRequired();
        builder.Property(x => x.AlteradoEm).IsRequired();
        builder.HasOne<ProdutoTarsys>().WithMany().HasForeignKey(x => x.Produto).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.Produto, x.Tipo, x.Item }).IsUnique().HasDatabaseName(IndiceItem);
    }
}

/// <summary>Mapeamento de <c>gestao.Fatura</c> e filhos (spec 008, data-model, research R4).</summary>
public sealed class FaturaConfiguration : IEntityTypeConfiguration<Fatura>
{
    /// <summary>Uma fatura por licença e ciclo (FR-006, SC-002).</summary>
    public const string IndiceCiclo = "IX_Fatura_LicencaId_CicloInicio";

    public void Configure(EntityTypeBuilder<Fatura> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("Fatura", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Produto).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Situacao).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.MotivoConferencia).HasMaxLength(500);
        builder.Property(x => x.MotivoCancelamento).HasMaxLength(200);
        builder.Property(x => x.MotivoProrrogacao).HasMaxLength(200);
        builder.Property(x => x.CriadaEm).IsRequired();
        builder.Property(x => x.Versao).IsRowVersion();
        builder.Ignore(x => x.Final);
        builder.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Licenca>().WithMany().HasForeignKey(x => x.LicencaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Itens).WithOne().HasForeignKey(x => x.FaturaId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Cobrancas).WithOne().HasForeignKey(x => x.FaturaId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Pagamentos).WithOne().HasForeignKey(x => x.FaturaId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Itens).HasField("_itens").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(x => x.Cobrancas).HasField("_cobrancas").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(x => x.Pagamentos).HasField("_pagamentos").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(x => new { x.LicencaId, x.CicloInicio }).IsUnique().HasDatabaseName(IndiceCiclo);
        builder.HasIndex(x => new { x.EmpresaId, x.Vencimento });
        builder.HasIndex(x => new { x.Situacao, x.Vencimento });
    }
}

public sealed class ItemFaturaConfiguration : IEntityTypeConfiguration<ItemFatura>
{
    public void Configure(EntityTypeBuilder<ItemFatura> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("ItemFatura", Esquemas.Gestao);
        builder.HasKey(x => new { x.FaturaId, x.Ordem });
        builder.Property(x => x.Ordem).ValueGeneratedNever();
        builder.Property(x => x.Tipo).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.Descricao).HasMaxLength(200).IsRequired();
    }
}

public sealed class CobrancaGatewayConfiguration : IEntityTypeConfiguration<CobrancaGateway>
{
    /// <summary>Uma cobrança por id do gateway.</summary>
    public const string IndiceExterno = "IX_CobrancaGateway_Provedor_IdExterno";

    public void Configure(EntityTypeBuilder<CobrancaGateway> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("CobrancaGateway", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Provedor).HasMaxLength(30).IsRequired();
        builder.Property(x => x.IdExterno).HasMaxLength(100).IsRequired();
        builder.Property(x => x.CodigoPix).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.QrBase64);
        builder.Property(x => x.Situacao).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.ExpiraEm).IsRequired();
        builder.Property(x => x.CriadaEm).IsRequired();
        builder.HasIndex(x => new { x.Provedor, x.IdExterno }).IsUnique().HasDatabaseName(IndiceExterno);
        builder.HasIndex(x => x.Situacao).HasFilter($"\"Situacao\" = '{nameof(SituacaoCobranca.Pendente)}'");
    }
}

public sealed class PagamentoFaturaConfiguration : IEntityTypeConfiguration<PagamentoFatura>
{
    /// <summary>Um pagamento por id do gateway: o aviso repetido não paga duas vezes (SC-003).</summary>
    public const string IndiceExterno = "IX_PagamentoFatura_Provedor_IdExterno";

    public void Configure(EntityTypeBuilder<PagamentoFatura> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("PagamentoFatura", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Forma).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.Provedor).HasMaxLength(30);
        builder.Property(x => x.IdExterno).HasMaxLength(100);
        builder.Property(x => x.Observacao).HasMaxLength(500);
        builder.Property(x => x.PagoEm).IsRequired();
        builder.HasIndex(x => new { x.Provedor, x.IdExterno }).IsUnique().HasFilter("\"IdExterno\" is not null").HasDatabaseName(IndiceExterno);
    }
}

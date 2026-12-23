using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Configurations;

/// <summary>Mapeamento de <c>gestao.Empresa</c> e <c>gestao.Unidade</c> (data-model.md da spec 002).</summary>
public sealed class EmpresaConfiguration : IEntityTypeConfiguration<Empresa>
{
    public const string IndiceCodigo = "IX_Empresa_Codigo";

    /// <summary>Empresa da Tarsys (seed): o staff é um acesso dela (ADR-0005).</summary>
    public static readonly Guid IdTarsys = Guid.Parse("0193a100-0000-7000-8000-000000000001");

    public static readonly Guid IdMatrizTarsys = Guid.Parse("0193a100-0000-7000-8000-000000000002");

    public void Configure(EntityTypeBuilder<Empresa> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("Empresa", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Codigo).HasMaxLength(20).IsRequired();
        builder.HasIndex(x => x.Codigo).IsUnique().HasDatabaseName(IndiceCodigo);
        builder.Property(x => x.Nome).HasMaxLength(150).IsRequired();
        builder.Property(x => x.NomeFantasia).HasMaxLength(150);
        builder.Property(x => x.Documento).HasMaxLength(14);
        builder.Property(x => x.ContatoNome).HasMaxLength(150);
        builder.Property(x => x.ContatoEmail).HasMaxLength(254);
        builder.Property(x => x.ContatoTelefone).HasMaxLength(20);
        builder.Property(x => x.FusoHorario).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Segmento).HasMaxLength(100);
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.CriadaEm).IsRequired();
        builder.Property(x => x.Versao).IsRowVersion(); // xmin (research R4)
        builder.HasMany(x => x.Unidades).WithOne().HasForeignKey(u => u.EmpresaId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(x => x.Unidades).HasField("_unidades").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasData(new
        {
            Id = IdTarsys,
            Codigo = "TARSYS",
            Nome = "Tarsys Tecnologia",
            FusoHorario = FusoHorario.Padrao,
            Status = StatusEmpresa.Ativa,
            CriadaEm = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
        });
    }
}

public sealed class UnidadeConfiguration : IEntityTypeConfiguration<Unidade>
{
    public const string IndiceNome = "IX_Unidade_EmpresaId_NomeNormalizado";

    public void Configure(EntityTypeBuilder<Unidade> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("Unidade", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        builder.Property(x => x.NomeNormalizado).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Ativa).IsRequired();
        builder.Property(x => x.CriadaEm).IsRequired();
        builder.HasIndex(x => new { x.EmpresaId, x.NomeNormalizado }).IsUnique().HasDatabaseName(IndiceNome);

        builder.HasData(new
        {
            Id = EmpresaConfiguration.IdMatrizTarsys,
            EmpresaId = EmpresaConfiguration.IdTarsys,
            Nome = "Matriz",
            NomeNormalizado = "matriz",
            Ativa = true,
            CriadaEm = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
        });
    }
}

public sealed class ProdutoTarsysConfiguration : IEntityTypeConfiguration<ProdutoTarsys>
{
    /// <summary>Chave primária (código); a corrida de dois cadastros do mesmo código cai aqui.</summary>
    public const string IndiceCodigo = "PK_ProdutoTarsys";

    public const string IndicePrefixo = "IX_ProdutoTarsys_PrefixoModulo";

    public void Configure(EntityTypeBuilder<ProdutoTarsys> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("ProdutoTarsys", Esquemas.Gestao);
        builder.HasKey(x => x.Codigo);
        builder.Property(x => x.Codigo).HasMaxLength(20);
        builder.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Licenciavel).IsRequired();
        builder.Property(x => x.PrefixoModulo).HasMaxLength(20).IsRequired();
        builder.HasIndex(x => x.PrefixoModulo).IsUnique().HasDatabaseName(IndicePrefixo);
        builder.Property<int?>("TokenAcessoMinutos");
        builder.Property<int?>("ColaboradorOciosoMinutos");
        builder.Property<int?>("ColaboradorMaximoHoras");
        builder.Property<int?>("PrivilegiadaOciosoMinutos");
        builder.Property<int?>("PrivilegiadaMaximoHoras");
        builder.Ignore(x => x.Sessao);
        builder.HasData(
            new ProdutoTarsys(ProdutoTarsys.Backoffice, "Backoffice", licenciavel: false, "BACKOFFICE."),
            new ProdutoTarsys(ProdutoTarsys.Crm, "Tarsys CRM", licenciavel: true, "CRM."),
            new ProdutoTarsys(ProdutoTarsys.TarsysBot, "TarsysBot", licenciavel: true, "BOT."));
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Integracao;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;
using Tarsys.Backoffice.Domain.Identidade.Suporte;
using Tarsys.Backoffice.Infrastructure.Persistence.Interceptors;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade.Configurations;

/// <summary>Mapeamento do schema <c>identidade</c> (data-model.md da spec 003).</summary>
public sealed class PessoaConfiguration : IEntityTypeConfiguration<Pessoa>
{
    public void Configure(EntityTypeBuilder<Pessoa> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("Pessoa");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Nome).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.HashSenha).HasMaxLength(200).Sensivel();
        builder.Property(x => x.Versao).IsRowVersion();
        builder.Ignore(x => x.TemSenha);
        builder.Ignore(x => x.PrecisaTrocarSenha);
    }
}

public sealed class AcessoConfiguration : IEntityTypeConfiguration<Acesso>
{
    public const string IndiceUsuario = "IX_Acesso_EmpresaId_Usuario";

    public void Configure(EntityTypeBuilder<Acesso> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("Acesso");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Usuario).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => new { x.EmpresaId, x.Usuario }).IsUnique().HasDatabaseName(IndiceUsuario);
        builder.Property(x => x.Situacao).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.Cargo).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.Versao).IsRowVersion();
        builder.HasOne<Pessoa>().WithMany().HasForeignKey(x => x.PessoaId).OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(x => x.Unidades);
        builder.Ignore(x => x.Produtos);
        builder.Ignore(x => x.TodasAsUnidades);
        builder.Ignore(x => x.RevogacaoPendente);

        builder.HasMany<AcessoUnidade>("_unidades").WithOne().HasForeignKey(u => u.AcessoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany<AcessoProduto>("_produtos").WithOne().HasForeignKey(p => p.AcessoId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation("_unidades").UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        builder.Navigation("_produtos").UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
    }
}

public sealed class AcessoUnidadeConfiguration : IEntityTypeConfiguration<AcessoUnidade>
{
    public void Configure(EntityTypeBuilder<AcessoUnidade> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("AcessoUnidade");
        builder.HasKey(x => new { x.AcessoId, x.UnidadeId });
    }
}

public sealed class AcessoProdutoConfiguration : IEntityTypeConfiguration<AcessoProduto>
{
    public void Configure(EntityTypeBuilder<AcessoProduto> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("AcessoProduto");
        builder.HasKey(x => new { x.AcessoId, x.Produto });
        builder.Property(x => x.Produto).HasMaxLength(20);
    }
}

public sealed class SessaoLoginConfiguration : IEntityTypeConfiguration<SessaoLogin>
{
    public void Configure(EntityTypeBuilder<SessaoLogin> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("SessaoLogin").SemAuditoria();
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.EtapaPendente).HasMaxLength(20).HasConversion<string>();
        builder.Property(x => x.Amr).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Ip).HasMaxLength(45);
        builder.Property(x => x.Navegador).HasMaxLength(300);
        builder.HasOne<Acesso>().WithMany().HasForeignKey(x => x.AcessoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.AcessoId);
        builder.Ignore(x => x.Concluida);
    }
}

public sealed class CodigoVerificacaoConfiguration : IEntityTypeConfiguration<CodigoVerificacao>
{
    public void Configure(EntityTypeBuilder<CodigoVerificacao> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("CodigoVerificacao").SemAuditoria();
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.HashCodigo).HasMaxLength(64).IsRequired();
        builder.HasOne<SessaoLogin>().WithMany().HasForeignKey(x => x.SessaoLoginId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.SessaoLoginId);
        builder.Ignore(x => x.Esgotado);
    }
}

public sealed class TokenUsoUnicoConfiguration : IEntityTypeConfiguration<TokenUsoUnico>
{
    public void Configure(EntityTypeBuilder<TokenUsoUnico> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("TokenUsoUnico").SemAuditoria();
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Finalidade).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.HashToken).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.HashToken).IsUnique();
        builder.HasIndex(x => new { x.AcessoId, x.Finalidade });
        builder.HasOne<Acesso>().WithMany().HasForeignKey(x => x.AcessoId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class RegistroAutenticacaoConfiguration : IEntityTypeConfiguration<RegistroAutenticacao>
{
    public void Configure(EntityTypeBuilder<RegistroAutenticacao> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("RegistroAutenticacao").SemAuditoria();
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Evento).HasMaxLength(40).IsRequired().HasConversion<string>();
        builder.Property(x => x.Motivo).HasMaxLength(40);
        builder.Property(x => x.Ip).HasMaxLength(45);
        builder.Property(x => x.Navegador).HasMaxLength(300);
        builder.Property(x => x.CorrelationId).HasMaxLength(64);
        builder.HasIndex(x => x.OcorreuEm);
        builder.HasIndex(x => x.AcessoId);
        builder.HasIndex(x => x.SessaoSuporteId);
    }
}

/// <summary>
/// Credencial de integração (spec 009): empresa sem FK (schema gestao, Art. III). <c>SemAuditoria</c> porque os handlers
/// gravam os registros explícitos <c>Criado</c>, <c>Revogado</c> e <c>SegredoTrocado</c>.
/// </summary>
public sealed class CredencialIntegracaoConfiguration : IEntityTypeConfiguration<CredencialIntegracao>
{
    public void Configure(EntityTypeBuilder<CredencialIntegracao> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("CredencialIntegracao").SemAuditoria();
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Produto).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ClientId).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Descricao).HasMaxLength(CredencialIntegracao.DescricaoMaxima).IsRequired();
        builder.HasIndex(x => x.ClientId).IsUnique();
        builder.HasIndex(x => x.EmpresaId);
        builder.Ignore(x => x.Ativa);
    }
}

/// <summary>Sessão de suporte do staff (spec 006, data-model): empresa sem FK (schema gestao, Art. III).</summary>
public sealed class SessaoSuporteConfiguration : IEntityTypeConfiguration<SessaoSuporte>
{
    public void Configure(EntityTypeBuilder<SessaoSuporte> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("SessaoSuporte");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.StaffNome).HasMaxLength(SessaoSuporte.NomeMaximo).IsRequired();
        builder.Property(x => x.Produto).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Motivo).HasMaxLength(SessaoSuporte.MotivoMaximo).IsRequired();
        builder.Property(x => x.EncerradaPorNome).HasMaxLength(SessaoSuporte.NomeMaximo);
        builder.Property(x => x.MotivoEncerramento).HasMaxLength(30).HasConversion<string>();
        builder.Property(x => x.Versao).IsRowVersion();
        builder.HasOne<Acesso>().WithMany().HasForeignKey(x => x.StaffAcessoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.EmpresaId, x.IniciadaEm }).IsDescending(false, true);
        builder.HasIndex(x => new { x.StaffAcessoId, x.EmpresaId, x.Produto });
    }
}

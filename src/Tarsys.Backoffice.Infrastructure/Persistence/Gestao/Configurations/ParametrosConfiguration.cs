using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarsys.Backoffice.Domain.Gestao.Parametros;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Configurations;

/// <summary>Mapeamento de <c>gestao.ParametroDefinicao</c> e seed dos 12 <c>auth.*</c> (data-model.md, FR-017, FR-018).</summary>
public sealed class ParametroDefinicaoConfiguration : IEntityTypeConfiguration<ParametroDefinicao>
{
    public const string ModuloAuth = "BACKOFFICE.AUTH";

    /// <summary>Módulo interno dos parâmetros de cobrança (spec 008, research R10).</summary>
    public const string ModuloCobranca = "BACKOFFICE.COBRANCA";

    /// <summary>Índice único da chave (spec 007: duas criações juntas viram CONFLITO).</summary>
    public const string IndiceChave = "IX_ParametroDefinicao_Chave";

    public void Configure(EntityTypeBuilder<ParametroDefinicao> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("ParametroDefinicao", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Chave).HasMaxLength(150).IsRequired();
        builder.HasIndex(x => x.Chave).IsUnique();
        builder.Property(x => x.Tipo).HasMaxLength(20).IsRequired()
            .HasConversion(v => v.ToString().ToLowerInvariant(), v => Enum.Parse<TipoParametro>(v, true));
        builder.Property(x => x.ValorPadrao).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.Modulo).HasMaxLength(50).IsRequired();
        builder.Property(x => x.EscoposPermitidos)
            .HasField("_escoposPermitidos")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnType("varchar(20)[]")
            .IsRequired()
            .HasConversion(
                v => v.Select(e => e.ToString()).ToArray(),
                v => v.Select(e => Enum.Parse<EscopoParametro>(e)).ToList(),
                new ValueComparer<IReadOnlyList<EscopoParametro>>(
                    (a, b) => a!.SequenceEqual(b!),
                    v => v.Aggregate(0, (h, e) => HashCode.Combine(h, e)),
                    v => v.ToList()));
        builder.Property(x => x.Descricao).HasMaxLength(500).IsRequired();
        builder.Property(x => x.ValoresPermitidos).HasColumnType("jsonb");
        builder.Property(x => x.SomenteStaff).IsRequired();

        builder.HasData([.. SeedAuth(), .. SeedCobranca()]);
    }

    /// <summary>Os 12 parâmetros <c>auth.*</c> da visão §7.5, com ids fixos (o seed é idempotente por natureza).</summary>
    public static IEnumerable<ParametroDefinicao> SeedAuth()
    {
        (string Chave, int Padrao, int Min, int Max, string Descricao)[] itens =
        [
            ("auth.tokenAcesso.minutos", 10, 5, 15, "Validade do access token, em minutos."),
            ("auth.sessao.colaborador.maximoHoras", 12, 1, 16, "Duração máxima da sessão do Colaborador (o turno), em horas."),
            ("auth.sessao.colaborador.ociosoMinutos", 120, 5, 240, "Tempo sem renovar o token até a sessão do Colaborador cair, em minutos."),
            ("auth.sessao.privilegiada.maximoHoras", 12, 1, 12, "Duração máxima da sessão de Administrador, Gerente e Staff, em horas."),
            ("auth.sessao.privilegiada.ociosoMinutos", 30, 5, 60, "Tempo sem renovar o token até a sessão privilegiada cair, em minutos."),
            ("auth.codigoEmail.validadeMinutos", 10, 5, 15, "Validade do código de 2FA enviado por e-mail, em minutos."),
            ("auth.bloqueio.tentativas", 5, 3, 10, "Erros seguidos de senha até o bloqueio temporário."),
            ("auth.bloqueio.minutos", 15, 5, 60, "Duração do bloqueio temporário, em minutos."),
            ("auth.senhaProvisoria.validadeHoras", 72, 1, 168, "Validade da senha provisória, em horas."),
            ("auth.convite.validadeHoras", 72, 1, 168, "Validade do link de convite, em horas."),
            ("auth.senha.tamanhoMinimo", 8, 8, 64, "Tamanho mínimo da senha."),
            ("auth.suporte.duracaoMinutos", 60, 15, 240, "Duração da sessão de suporte do staff, em minutos."),
        ];

        return itens.Select((item, indice) => ParametroDefinicao.Criar(
            Guid.Parse(string.Create(CultureInfo.InvariantCulture, $"0193a000-0000-7000-8000-{indice + 1:D12}")),
            item.Chave, TipoParametro.Int, item.Padrao.ToString(CultureInfo.InvariantCulture), ModuloAuth,
            [EscopoParametro.Sistema, EscopoParametro.Empresa], item.Descricao, item.Min, item.Max, somenteStaff: true));
    }

    /// <summary>Os quatro <c>cobranca.*</c> da spec 008 (research R10), com ids fixos.</summary>
    public static IEnumerable<ParametroDefinicao> SeedCobranca()
    {
        (string Chave, int Padrao, int Min, int Max, string Descricao)[] itens =
        [
            ("cobranca.antecedenciaDias", 5, 1, 28, "Quantos dias antes do vencimento a fatura é gerada."),
            ("cobranca.toleranciaDias", 7, 0, 60, "Dias depois do vencimento até a licença ser suspensa por falta de pagamento."),
            ("cobranca.lembreteDias", 3, 1, 30, "Dias depois do vencimento em que vai o segundo lembrete."),
            ("cobranca.diasPrimeiroVencimento", 3, 0, 30, "Prazo da primeira fatura, em dias, contado da ativação paga."),
        ];

        return itens.Select((item, indice) => ParametroDefinicao.Criar(
            Guid.Parse(string.Create(CultureInfo.InvariantCulture, $"0193a000-0000-7000-8001-{indice + 1:D12}")),
            item.Chave, TipoParametro.Int, item.Padrao.ToString(CultureInfo.InvariantCulture), ModuloCobranca,
            [EscopoParametro.Sistema, EscopoParametro.Empresa], item.Descricao, item.Min, item.Max, somenteStaff: true));
    }
}

/// <summary>Mapeamento de <c>gestao.ParametroValor</c> (data-model.md).</summary>
public sealed class ParametroValorConfiguration : IEntityTypeConfiguration<ParametroValor>
{
    /// <summary>Índice único (definição, escopo, id do escopo): dois valores juntos no mesmo escopo viram CONFLITO.</summary>
    public const string IndiceEscopo = "IX_ParametroValor_DefinicaoId_Escopo_EscopoId";

    public void Configure(EntityTypeBuilder<ParametroValor> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("ParametroValor", Esquemas.Gestao);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Escopo).HasMaxLength(20).IsRequired().HasConversion<string>();
        builder.Property(x => x.Valor).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.AlteradoEm).IsRequired();
        builder.HasOne<ParametroDefinicao>().WithMany().HasForeignKey(x => x.DefinicaoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.DefinicaoId, x.Escopo, x.EscopoId }).IsUnique();
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Comum;

/// <summary>
/// Chave do Data Protection do ASP.NET Core guardada no banco (research R12 da spec 003): sobrevive a deploy e é
/// compartilhada entre instâncias. O XML vem cifrado por certificado em Staging e Production.
/// </summary>
public sealed class ChaveDataProtection
{
    public int Id { get; set; }
    public string? NomeAmigavel { get; set; }
    public string Xml { get; set; } = string.Empty;
}

public sealed class ChaveDataProtectionConfiguration : IEntityTypeConfiguration<ChaveDataProtection>
{
    public void Configure(EntityTypeBuilder<ChaveDataProtection> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("ChaveDataProtection");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityAlwaysColumn();
        builder.Property(x => x.NomeAmigavel).HasMaxLength(100);
        builder.Property(x => x.Xml).IsRequired();
    }
}

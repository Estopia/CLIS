using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Clis.Infrastructure.Persistence.Access;

internal sealed class SignInTransactionConfiguration : IEntityTypeConfiguration<SignInTransactionRow>
{
    public void Configure(EntityTypeBuilder<SignInTransactionRow> builder)
    {
        builder.ToTable("SignInTransaction", "access");
        builder.HasKey(row => row.Digest);
        builder.Property(row => row.Digest).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(row => row.SessionDigest).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(row => row.KeyVersion).HasMaxLength(128);
        builder.HasIndex(row => row.RetentionExpiresAtUtc);
    }
}

internal sealed class SessionRecordConfiguration : IEntityTypeConfiguration<SessionRecordRow>
{
    public void Configure(EntityTypeBuilder<SessionRecordRow> builder)
    {
        builder.ToTable("SessionRecord", "access");
        builder.HasKey(row => row.Digest);
        builder.Property(row => row.Digest).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(row => row.KeyVersion).HasMaxLength(128);
        builder.HasIndex(row => row.ExpiresAtUtc);
    }
}

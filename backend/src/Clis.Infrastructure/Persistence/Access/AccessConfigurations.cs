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

internal sealed class MembershipGrantConfiguration : IEntityTypeConfiguration<MembershipGrantRow>
{
    public void Configure(EntityTypeBuilder<MembershipGrantRow> builder)
    {
        builder.ToTable("MembershipGrant", "access");
        builder.HasKey(row => row.Id);
        // At most one active grant per key; revoked grants stay as history until retention erases them.
        builder.HasIndex(row => new { row.TenantId, row.ObjectId, row.OrganisationId, row.LaboratoryId, row.Permission })
            .IsUnique()
            .HasFilter("[RevokedAtUtc] IS NULL");
        builder.HasIndex(row => row.RevokedAtUtc);
        builder.HasIndex(row => row.ValidUntilUtc);
    }
}

internal sealed class MembershipGrantEventConfiguration : IEntityTypeConfiguration<MembershipGrantEventRow>
{
    public void Configure(EntityTypeBuilder<MembershipGrantEventRow> builder)
    {
        builder.ToTable("MembershipGrantEvent", "access");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Reason).HasMaxLength(256);
        builder.Property(row => row.CorrelationId).HasMaxLength(128);
        builder.HasOne<MembershipGrantRow>().WithMany().HasForeignKey(row => row.GrantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.GrantId, row.OccurredAtUtc });
    }
}

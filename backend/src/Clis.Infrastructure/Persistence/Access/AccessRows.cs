namespace Clis.Infrastructure.Persistence.Access;

public enum SignInTransactionStatus : byte { Pending = 0, Claimed = 1, Completed = 2, Cancelled = 3 }

public sealed class SignInTransactionRow
{
    public string Digest { get; set; } = "";
    public SignInTransactionStatus Status { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset RetentionExpiresAtUtc { get; set; }
    public string? SessionDigest { get; set; }
    public byte[]? Ciphertext { get; set; }
    public byte[]? Nonce { get; set; }
    public byte[]? Tag { get; set; }
    public byte[]? WrappedKey { get; set; }
    public string? KeyVersion { get; set; }
}

public sealed class SessionRecordRow
{
    public string Digest { get; set; } = "";
    public Guid? TenantId { get; set; }
    public Guid? ObjectId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public byte[]? Ciphertext { get; set; }
    public byte[]? Nonce { get; set; }
    public byte[]? Tag { get; set; }
    public byte[]? WrappedKey { get; set; }
    public string? KeyVersion { get; set; }
}

public enum MembershipEventAction : byte { Granted = 0, Revoked = 1 }

public sealed class MembershipGrantRow
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ObjectId { get; set; }
    public Guid OrganisationId { get; set; }
    public Guid LaboratoryId { get; set; }
    public int Permission { get; set; }
    public DateTimeOffset ValidFromUtc { get; set; }
    public DateTimeOffset? ValidUntilUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
}

public sealed class MembershipGrantEventRow
{
    public Guid Id { get; set; }
    public Guid GrantId { get; set; }
    public MembershipEventAction Action { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
    public Guid TenantId { get; set; }
    public Guid ObjectId { get; set; }
    public Guid OrganisationId { get; set; }
    public Guid LaboratoryId { get; set; }
    public int Permission { get; set; }
    public Guid ActorTenantId { get; set; }
    public Guid ActorObjectId { get; set; }
    // An approval reference only: it must never hold names, e-mail addresses or health data.
    public string Reason { get; set; } = "";
    public string CorrelationId { get; set; } = "";
}

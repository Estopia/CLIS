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

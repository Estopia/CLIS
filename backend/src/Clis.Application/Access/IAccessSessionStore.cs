namespace Clis.Application.Access;

public sealed record NewSignInTransaction(string Digest, string State, string Nonce, string CodeVerifier);

public sealed record ClaimedSignInTransaction(string State, string Nonce, string CodeVerifier, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

public sealed record SignInCompletion(string TransactionDigest, string SessionDigest, string? PreviousSessionDigest, AccessSubject Subject, string AccessToken, DateTimeOffset ExpiresAt);

public sealed record StoredSession(AccessSubject Subject, string AccessToken, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

/// <summary>Operations are atomic across API instances; implementations throw <see cref="AccessStoreUnavailableException"/> on any infrastructure failure.</summary>
public interface IAccessSessionStore
{
    Task<bool> CreateTransactionAsync(NewSignInTransaction transaction, CancellationToken cancellationToken);

    Task<ClaimedSignInTransaction?> ClaimTransactionAsync(string transactionDigest, CancellationToken cancellationToken);

    Task<bool> CompleteSignInAsync(SignInCompletion completion, CancellationToken cancellationToken);

    Task CancelSignInAsync(string transactionDigest, CancellationToken cancellationToken);

    Task<StoredSession?> GetSessionAsync(string sessionDigest, CancellationToken cancellationToken);

    Task DeleteSessionAsync(string sessionDigest, CancellationToken cancellationToken);
}

namespace Clis.Application.Access;

public record NewSignInTransaction(string Digest, string State, string Nonce, string CodeVerifier);

public record ClaimedSignInTransaction(string State, string Nonce, string CodeVerifier, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

public record SignInCompletion(string TransactionDigest, string SessionDigest, string? PreviousSessionDigest, AccessSubject Subject, string AccessToken, DateTimeOffset ExpiresAt);

public record StoredSession(AccessSubject Subject, string AccessToken, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

public interface IAccessSessionStore
{
    Task<bool> CreateTransactionAsync(NewSignInTransaction transaction, CancellationToken cancellationToken);

    Task<ClaimedSignInTransaction?> ClaimTransactionAsync(string transactionDigest, CancellationToken cancellationToken);

    Task<bool> CompleteSignInAsync(SignInCompletion completion, CancellationToken cancellationToken);

    Task CancelSignInAsync(string transactionDigest, CancellationToken cancellationToken);

    Task<StoredSession?> GetSessionAsync(string sessionDigest, CancellationToken cancellationToken);

    Task DeleteSessionAsync(string sessionDigest, CancellationToken cancellationToken);
}

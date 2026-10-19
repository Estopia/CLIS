using Clis.Application.Access;

namespace Clis.Infrastructure.Access;

/// <summary>Default registration. Every operation reports unavailable; nothing can create an authenticated session.</summary>
public sealed class UnavailableAccessSessionStore : IAccessSessionStore
{
    public Task<bool> CreateTransactionAsync(NewSignInTransaction transaction, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
    public Task<ClaimedSignInTransaction?> ClaimTransactionAsync(string transactionDigest, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
    public Task<bool> CompleteSignInAsync(SignInCompletion completion, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
    public Task CancelSignInAsync(string transactionDigest, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
    public Task<StoredSession?> GetSessionAsync(string sessionDigest, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
    public Task DeleteSessionAsync(string sessionDigest, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
}

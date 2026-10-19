using Clis.Application.Access;

namespace Clis.Integration.Tests;

/// <summary>Test double. It is not a runtime identity store and must never leave the test assembly.</summary>
internal sealed class RecordingAccessSessionStore : IAccessSessionStore
{
    public List<string> Calls { get; } = [];
    public SignInCompletion? Completion { get; private set; }
    public bool Unavailable { get; set; }
    public bool CompleteResult { get; set; } = true;
    public StoredSession? Session { get; set; }
    public ClaimedSignInTransaction? Claimed { get; set; }

    private Task Record(string call)
    {
        Calls.Add(call);
        return Unavailable ? throw new AccessStoreUnavailableException() : Task.CompletedTask;
    }

    public async Task<bool> CreateTransactionAsync(NewSignInTransaction transaction, CancellationToken cancellationToken)
    {
        await Record("create");
        return true;
    }

    public async Task<ClaimedSignInTransaction?> ClaimTransactionAsync(string transactionDigest, CancellationToken cancellationToken)
    {
        await Record("claim");
        return Claimed;
    }

    public async Task<bool> CompleteSignInAsync(SignInCompletion completion, CancellationToken cancellationToken)
    {
        await Record("complete");
        Completion = completion;
        return CompleteResult;
    }

    public Task CancelSignInAsync(string transactionDigest, CancellationToken cancellationToken) => Record("cancel");

    public async Task<StoredSession?> GetSessionAsync(string sessionDigest, CancellationToken cancellationToken)
    {
        await Record("get");
        return Session;
    }

    public Task DeleteSessionAsync(string sessionDigest, CancellationToken cancellationToken) => Record("delete");
}

using Clis.Application.Access;

namespace Clis.Integration.Tests;

/// <summary>Test double. It is not a runtime identity store and must never leave the test assembly.</summary>
internal sealed class RecordingAccessSessionStore : IAccessSessionStore
{
    public List<StoreCall> Invocations { get; } = [];
    public List<string> Calls => [.. Invocations.Select(call => call.Name)];
    public SignInCompletion? Completion { get; private set; }
    public bool Unavailable { get; set; }
    public bool CompleteResult { get; set; } = true;
    public StoredSession? Session { get; set; }
    public ClaimedSignInTransaction? Claimed { get; set; }

    private Task Record(string call, object argument)
    {
        Invocations.Add(new StoreCall(call, argument));
        return Unavailable ? throw new AccessStoreUnavailableException() : Task.CompletedTask;
    }

    public async Task<bool> CreateTransactionAsync(NewSignInTransaction transaction, CancellationToken cancellationToken)
    {
        await Record("create", transaction);
        return true;
    }

    public async Task<ClaimedSignInTransaction?> ClaimTransactionAsync(string transactionDigest, CancellationToken cancellationToken)
    {
        await Record("claim", transactionDigest);
        return Claimed;
    }

    public async Task<bool> CompleteSignInAsync(SignInCompletion completion, CancellationToken cancellationToken)
    {
        await Record("complete", completion);
        Completion = completion;
        return CompleteResult;
    }

    public Task CancelSignInAsync(string transactionDigest, CancellationToken cancellationToken) => Record("cancel", transactionDigest);

    public async Task<StoredSession?> GetSessionAsync(string sessionDigest, CancellationToken cancellationToken)
    {
        await Record("get", sessionDigest);
        return Session;
    }

    public Task DeleteSessionAsync(string sessionDigest, CancellationToken cancellationToken) => Record("delete", sessionDigest);
}

internal sealed record StoreCall(string Name, object Argument);

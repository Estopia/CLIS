using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence.Access;

public static class AccessCleanup
{
    // A completed transaction is the only link for revoking its session, so it outlives the session's expiry by this margin.
    public static readonly TimeSpan TransactionRetentionGrace = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Deletes expired sign-in transactions and sessions, at most <paramref name="batchSize"/> per table, and
    /// returns the number of rows removed. Each table is one atomic <c>DELETE</c> bounded by <c>TOP</c>.
    /// </summary>
    public static async Task<int> RunAsync(ClisDbContext db, DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);

        var transactionCutoff = now - TransactionRetentionGrace;
        var removed = await db.SignInTransactions
            .Where(row => row.RetentionExpiresAtUtc <= transactionCutoff)
            .OrderBy(row => row.RetentionExpiresAtUtc)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);

        return removed + await db.SessionRecords
            .Where(row => row.ExpiresAtUtc <= now)
            .OrderBy(row => row.ExpiresAtUtc)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);
    }
}

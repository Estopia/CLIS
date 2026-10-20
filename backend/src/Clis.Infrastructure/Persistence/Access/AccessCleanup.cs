using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence.Access;

public static class AccessCleanup
{
    /// <summary>
    /// Deletes expired sign-in transactions and sessions, at most <paramref name="batchSize"/> per table, and
    /// returns the number of rows removed. Each table is one atomic <c>DELETE</c> bounded by <c>TOP</c>.
    /// </summary>
    public static async Task<int> RunAsync(ClisDbContext db, DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);

        var removed = await db.SignInTransactions
            .Where(row => row.RetentionExpiresAtUtc <= now)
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

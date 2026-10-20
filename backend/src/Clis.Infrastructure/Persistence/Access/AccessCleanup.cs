using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence.Access;

public static class AccessCleanup
{
    // A completed transaction is the only link for revoking its session, so it outlives the session's expiry by this margin.
    public static readonly TimeSpan TransactionRetentionGrace = TimeSpan.FromMinutes(1);

    // ADR-0007 (20 October 2026): an ended grant is erased with its events after this period; never disappearing, never open-ended.
    public const int DefaultMembershipRetentionMonths = 24;
    public const int MinimumMembershipRetentionMonths = 12;
    public const int MaximumMembershipRetentionMonths = 36;

    /// <summary>
    /// Deletes expired sign-in transactions and sessions, and revoked or expired membership grants with all their events once
    /// they ended <paramref name="membershipRetentionMonths"/> ago, at most <paramref name="batchSize"/> per table, and
    /// returns the number of rows removed. Each table is one atomic <c>DELETE</c> bounded by <c>TOP</c>; the membership
    /// events and grants of one batch are removed in one transaction, events first, and a grant leaves only when no event is left.
    /// </summary>
    public static async Task<int> RunAsync(ClisDbContext db, DateTimeOffset now, int batchSize,
        int membershipRetentionMonths, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(membershipRetentionMonths, MinimumMembershipRetentionMonths);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(membershipRetentionMonths, MaximumMembershipRetentionMonths);

        var transactionCutoff = now - TransactionRetentionGrace;
        var removed = await db.SignInTransactions
            .Where(row => row.RetentionExpiresAtUtc <= transactionCutoff)
            .OrderBy(row => row.RetentionExpiresAtUtc)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);

        removed += await db.SessionRecords
            .Where(row => row.ExpiresAtUtc <= now)
            .OrderBy(row => row.ExpiresAtUtc)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);

        return removed + await RemoveEndedMembershipsAsync(db, now, batchSize, membershipRetentionMonths, cancellationToken);
    }

    private static async Task<int> RemoveEndedMembershipsAsync(ClisDbContext db, DateTimeOffset now, int batchSize,
        int membershipRetentionMonths, CancellationToken cancellationToken)
    {
        var cutoff = now.AddMonths(-membershipRetentionMonths);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // A grant ended when it was revoked or expired, whichever came first; an active grant never matches.
        var events = await db.MembershipGrantEvents
            .Where(entry => db.MembershipGrants.Any(grant => grant.Id == entry.GrantId &&
                (grant.RevokedAtUtc <= cutoff || grant.ValidUntilUtc <= cutoff)))
            .OrderBy(entry => entry.OccurredAtUtc)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);

        var grants = await db.MembershipGrants
            .Where(grant => (grant.RevokedAtUtc <= cutoff || grant.ValidUntilUtc <= cutoff) &&
                !db.MembershipGrantEvents.Any(entry => entry.GrantId == grant.Id))
            .OrderBy(grant => grant.Id)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return events + grants;
    }
}

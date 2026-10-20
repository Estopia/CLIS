using Clis.Infrastructure.Persistence;
using Clis.Infrastructure.Persistence.Access;
using Microsoft.EntityFrameworkCore;

namespace Clis.Integration.Tests;

public sealed class AccessCleanupTests(SqlDatabaseFixture fixture) : IClassFixture<SqlDatabaseFixture>
{
    private SqlTestDatabase Database => fixture.Database
        ?? throw new InvalidOperationException("The SQL test database is only available when CLIS_SQL_TESTS=required.");

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Cleanup_rejects_a_batch_size_below_one_before_touching_the_database(int batchSize)
    {
        await using var context = new ClisDbContext(new DbContextOptions<ClisDbContext>());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            AccessCleanup.RunAsync(context, DateTimeOffset.UtcNow, batchSize, default));
    }

    [SqlServerFact]
    public async Task Cleanup_removes_only_rows_past_their_expiry_in_bounded_batches()
    {
        await ResetAsync();
        var now = DateTimeOffset.UtcNow;
        var survivors = new List<string>();
        await using (var seed = Database.CreateContext())
        {
            for (var i = 0; i < 5; i++)
            {
                seed.SignInTransactions.Add(Transaction($"a{i}", expires: now.AddMinutes(-5), retention: now.AddMinutes(-5)));
            }

            seed.SignInTransactions.Add(Transaction("b0", expires: now.AddMinutes(-9), retention: now - AccessCleanup.TransactionRetentionGrace));
            survivors.Add(Add(seed, Transaction("b1", expires: now.AddMinutes(-9), retention: now)));
            survivors.Add(Add(seed, Transaction("b2", expires: now.AddMinutes(-9), retention: now - AccessCleanup.TransactionRetentionGrace + TimeSpan.FromSeconds(1))));
            survivors.Add(Add(seed, Transaction("c0", expires: now.AddMinutes(5), retention: now.AddMinutes(5))));
            survivors.Add(Add(seed, Transaction("c1", expires: now.AddMinutes(-1), retention: now.AddMinutes(30))));

            seed.SessionRecords.Add(Session("d0", expires: now.AddMinutes(-1), revoked: null));
            seed.SessionRecords.Add(Session("d1", expires: now, revoked: null));
            seed.SessionRecords.Add(Session("d2", expires: now.AddMinutes(-3), revoked: now.AddMinutes(-4)));
            survivors.Add(Add(seed, Session("e0", expires: now.AddMinutes(10), revoked: null)));
            survivors.Add(Add(seed, Session("e1", expires: now.AddMinutes(10), revoked: now.AddMinutes(-1))));
            await seed.SaveChangesAsync();
        }

        await using var context = Database.CreateContext();
        var total = await AccessCleanup.RunAsync(context, now, batchSize: 2, default);
        Assert.InRange(total, 1, 4);
        Assert.True(await Database.ScalarAsync<int>(
            $"SELECT COUNT(*) FROM access.SignInTransaction WHERE RetentionExpiresAtUtc <= '{now:O}'") >= 4,
            "One run must not delete more than the batch size per table.");

        int removed;
        do
        {
            removed = await AccessCleanup.RunAsync(context, now, batchSize: 2, default);
            total += removed;
        }
        while (removed > 0);

        Assert.Equal(9, total);
        Assert.Equal(0, await AccessCleanup.RunAsync(context, now, batchSize: 10, default));
        var remaining = new List<string>();
        remaining.AddRange(await context.SignInTransactions.Select(row => row.Digest).ToListAsync());
        remaining.AddRange(await context.SessionRecords.Select(row => row.Digest).ToListAsync());
        Assert.Equal(survivors.Order(), remaining.Order());
    }

    [SqlServerFact]
    public async Task Cleanup_with_a_cancelled_token_stops_and_deletes_nothing()
    {
        await ResetAsync();
        var now = DateTimeOffset.UtcNow;
        await using (var seed = Database.CreateContext())
        {
            seed.SignInTransactions.Add(Transaction("f0", expires: now.AddMinutes(-5), retention: now.AddMinutes(-5)));
            seed.SessionRecords.Add(Session("f1", expires: now.AddMinutes(-5), revoked: null));
            await seed.SaveChangesAsync();
        }

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await using var context = Database.CreateContext();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            AccessCleanup.RunAsync(context, now, batchSize: 10, cancelled.Token));

        Assert.Equal(1, await Database.ScalarAsync<int>("SELECT COUNT(*) FROM access.SignInTransaction"));
        Assert.Equal(1, await Database.ScalarAsync<int>("SELECT COUNT(*) FROM access.SessionRecord"));
    }

    private async Task ResetAsync() =>
        await Database.ExecuteAsync("DELETE FROM access.SignInTransaction; DELETE FROM access.SessionRecord;");

    private static string Add(ClisDbContext context, SignInTransactionRow row)
    {
        context.SignInTransactions.Add(row);
        return row.Digest;
    }

    private static string Add(ClisDbContext context, SessionRecordRow row)
    {
        context.SessionRecords.Add(row);
        return row.Digest;
    }

    private static SignInTransactionRow Transaction(string tag, DateTimeOffset expires, DateTimeOffset retention) => new()
    {
        Digest = Digest(tag),
        Status = SignInTransactionStatus.Pending,
        CreatedAtUtc = expires.AddMinutes(-5),
        ExpiresAtUtc = expires,
        RetentionExpiresAtUtc = retention
    };

    private static SessionRecordRow Session(string tag, DateTimeOffset expires, DateTimeOffset? revoked) => new()
    {
        Digest = Digest(tag),
        CreatedAtUtc = expires.AddMinutes(-20),
        ExpiresAtUtc = expires,
        RevokedAtUtc = revoked
    };

    private static string Digest(string tag) => tag.PadLeft(64, '0');
}

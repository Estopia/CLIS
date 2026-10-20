using Clis.Infrastructure.Persistence;
using Clis.Infrastructure.Persistence.Access;
using Clis.Worker;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Clis.Integration.Tests;

public sealed class AccessCleanupTests(SqlDatabaseFixture fixture) : IClassFixture<SqlDatabaseFixture>
{
    private const int Months = AccessCleanup.DefaultMembershipRetentionMonths;

    private SqlTestDatabase Database => fixture.Database
        ?? throw new InvalidOperationException("The SQL test database is only available when CLIS_SQL_TESTS=required.");

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Cleanup_rejects_a_batch_size_below_one_before_touching_the_database(int batchSize)
    {
        await using var context = new ClisDbContext(new DbContextOptions<ClisDbContext>());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            AccessCleanup.RunAsync(context, DateTimeOffset.UtcNow, batchSize, Months, default));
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
        var total = await AccessCleanup.RunAsync(context, now, 2, Months, default);
        Assert.InRange(total, 1, 4);
        Assert.True(await Database.ScalarAsync<int>(
            $"SELECT COUNT(*) FROM access.SignInTransaction WHERE RetentionExpiresAtUtc <= '{now:O}'") >= 4,
            "One run must not delete more than the batch size per table.");

        int removed;
        do
        {
            removed = await AccessCleanup.RunAsync(context, now, 2, Months, default);
            total += removed;
        }
        while (removed > 0);

        Assert.Equal(9, total);
        Assert.Equal(0, await AccessCleanup.RunAsync(context, now, 10, Months, default));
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
            AccessCleanup.RunAsync(context, now, 10, Months, cancelled.Token));

        Assert.Equal(1, await Database.ScalarAsync<int>("SELECT COUNT(*) FROM access.SignInTransaction"));
        Assert.Equal(1, await Database.ScalarAsync<int>("SELECT COUNT(*) FROM access.SessionRecord"));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(37)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Cleanup_rejects_a_membership_retention_outside_twelve_to_thirty_six_months_before_touching_the_database(int months)
    {
        await using var context = new ClisDbContext(new DbContextOptions<ClisDbContext>());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            AccessCleanup.RunAsync(context, DateTimeOffset.UtcNow, 10, months, default));
    }

    [SqlServerFact]
    public async Task A_grant_ended_23_months_ago_survives_25_months_is_erased_with_all_its_events_and_an_active_grant_keeps_old_events()
    {
        await ResetAsync();
        var now = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);
        var recent = await SeedGrantAsync(revoked: now.AddMonths(-23), validUntil: null, events: 2, oldest: now.AddMonths(-40));
        var old = await SeedGrantAsync(revoked: now.AddMonths(-25), validUntil: null, events: 3, oldest: now.AddMonths(-40));
        var active = await SeedGrantAsync(revoked: null, validUntil: null, events: 2, oldest: now.AddMonths(-40));

        await DrainAsync(now, batchSize: 100);

        Assert.Equal((1, 2), await CountsAsync(recent));
        Assert.Equal((0, 0), await CountsAsync(old));
        Assert.Equal((1, 2), await CountsAsync(active));
    }

    [SqlServerFact]
    public async Task Retention_counts_from_whichever_end_came_first_and_includes_the_exact_boundary()
    {
        await ResetAsync();
        var now = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);
        var cutoff = now.AddMonths(-Months);
        var survivors = new[]
        {
            await SeedGrantAsync(revoked: cutoff.AddSeconds(1), validUntil: null, events: 2),
            await SeedGrantAsync(revoked: null, validUntil: now.AddMonths(-23), events: 2),
            await SeedGrantAsync(revoked: null, validUntil: now.AddMonths(1), events: 2),
            await SeedGrantAsync(revoked: now.AddMonths(-1), validUntil: cutoff.AddSeconds(1), events: 2)
        };
        var erased = new[]
        {
            await SeedGrantAsync(revoked: cutoff, validUntil: null, events: 2),
            await SeedGrantAsync(revoked: null, validUntil: now.AddMonths(-25), events: 2),
            await SeedGrantAsync(revoked: now.AddMonths(-1), validUntil: now.AddMonths(-25), events: 2),
            await SeedGrantAsync(revoked: now.AddMonths(-25), validUntil: now.AddMonths(12), events: 2)
        };

        await DrainAsync(now, batchSize: 100);

        foreach (var id in survivors) Assert.Equal((1, 2), await CountsAsync(id));
        foreach (var id in erased) Assert.Equal((0, 0), await CountsAsync(id));
        Assert.Equal(survivors.Length, await Database.ScalarAsync<int>("SELECT COUNT(*) FROM access.MembershipGrant"));
        Assert.Equal(survivors.Length * 2, await Database.ScalarAsync<int>("SELECT COUNT(*) FROM access.MembershipGrantEvent"));
    }

    [SqlServerFact]
    public async Task Membership_erasure_is_bounded_and_a_grant_leaves_only_with_its_last_event()
    {
        await ResetAsync();
        var now = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);
        var ended = await SeedGrantAsync(revoked: now.AddMonths(-25), validUntil: null, events: 5);
        var active = await SeedGrantAsync(revoked: null, validUntil: null, events: 3);
        await using var context = Database.CreateContext();

        var total = 0;
        int removed;
        do
        {
            removed = await AccessCleanup.RunAsync(context, now, 2, Months, default);
            Assert.InRange(removed, 0, 4);
            total += removed;
            var (grants, events) = await CountsAsync(ended);
            Assert.Equal(events == 0 ? 0 : 1, grants);
            Assert.Equal((1, 3), await CountsAsync(active));
        }
        while (removed > 0);

        Assert.Equal(6, total);
        Assert.Equal((0, 0), await CountsAsync(ended));
    }

    [SqlServerFact]
    public async Task The_configured_retention_reaches_the_worker_cleanup_operation()
    {
        await ResetAsync();
        var now = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);
        var id = await SeedGrantAsync(revoked: now.AddMonths(-13), validUntil: null, events: 2);

        Assert.Equal(0, await RunOperationAsync(now, retention: null));
        Assert.Equal((1, 2), await CountsAsync(id));
        Assert.Equal(3, await RunOperationAsync(now, retention: "12"));
        Assert.Equal((0, 0), await CountsAsync(id));
    }

    private async Task<int> RunOperationAsync(DateTimeOffset now, string? retention)
    {
        var settings = new Dictionary<string, string?> { ["Persistence:Enabled"] = "true", ["AccessStore:Enabled"] = "true" };
        if (retention is not null) settings["AccessCleanup:MembershipRetentionMonths"] = retention;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddAccessCleanup(configuration);
        services.AddScoped(_ => Database.CreateContext());
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IAccessCleanupOperation>().RunAsync(now, 100, default);
    }

    private async Task DrainAsync(DateTimeOffset now, int batchSize)
    {
        await using var context = Database.CreateContext();
        while (await AccessCleanup.RunAsync(context, now, batchSize, Months, default) > 0)
        {
        }
    }

    private async Task<Guid> SeedGrantAsync(DateTimeOffset? revoked, DateTimeOffset? validUntil, int events, DateTimeOffset? oldest = null)
    {
        var first = oldest ?? DateTimeOffset.UtcNow.AddMonths(-40);
        var grant = new MembershipGrantRow
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            ObjectId = Guid.NewGuid(),
            OrganisationId = Guid.NewGuid(),
            LaboratoryId = Guid.NewGuid(),
            Permission = 0,
            ValidFromUtc = first,
            ValidUntilUtc = validUntil,
            RevokedAtUtc = revoked
        };
        await using var seed = Database.CreateContext();
        seed.MembershipGrants.Add(grant);
        for (var i = 0; i < events; i++)
        {
            seed.MembershipGrantEvents.Add(new MembershipGrantEventRow
            {
                Id = Guid.NewGuid(),
                GrantId = grant.Id,
                Action = i == 0 ? MembershipEventAction.Granted : MembershipEventAction.Revoked,
                OccurredAtUtc = first.AddDays(i),
                TenantId = grant.TenantId,
                ObjectId = grant.ObjectId,
                OrganisationId = grant.OrganisationId,
                LaboratoryId = grant.LaboratoryId,
                Permission = grant.Permission,
                ActorTenantId = Guid.NewGuid(),
                ActorObjectId = Guid.NewGuid(),
                Reason = "synthetic-approval-1",
                CorrelationId = "cleanup-test"
            });
        }

        await seed.SaveChangesAsync();
        return grant.Id;
    }

    private async Task<(int Grants, int Events)> CountsAsync(Guid grantId) => (
        await Database.ScalarAsync<int>($"SELECT COUNT(*) FROM access.MembershipGrant WHERE Id = '{grantId}'"),
        await Database.ScalarAsync<int>($"SELECT COUNT(*) FROM access.MembershipGrantEvent WHERE GrantId = '{grantId}'"));

    private async Task ResetAsync() => await Database.ExecuteAsync(
        "DELETE FROM access.SignInTransaction; DELETE FROM access.SessionRecord; " +
        "DELETE FROM access.MembershipGrantEvent; DELETE FROM access.MembershipGrant;");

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

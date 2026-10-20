using Clis.Application.Access;
using Clis.Infrastructure.Persistence;
using Clis.Infrastructure.Persistence.Access;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Clis.Integration.Tests;

public sealed class SqlMembershipTests(SqlDatabaseFixture fixture) : IClassFixture<SqlDatabaseFixture>
{
    private const int PermissionDenied = 229;
    private static readonly DateTimeOffset Start = new(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);

    private SqlTestDatabase Database => fixture.Database
        ?? throw new InvalidOperationException("The SQL test database is only available when CLIS_SQL_TESTS=required.");

    [SqlServerFact]
    public async Task Only_an_exact_active_grant_authorises_the_permission()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();
        await Grant(time, subject, scope, actor);
        var store = Store(time);

        Assert.True(await store.HasPermissionAsync(subject, scope, LaboratoryPermission.Read, default));
        Assert.False(await store.HasPermissionAsync(subject with { ObjectId = Guid.NewGuid() }, scope, LaboratoryPermission.Read, default));
        Assert.False(await store.HasPermissionAsync(subject with { TenantId = Guid.NewGuid() }, scope, LaboratoryPermission.Read, default));
        Assert.False(await store.HasPermissionAsync(subject, scope with { OrganisationId = Guid.NewGuid() }, LaboratoryPermission.Read, default));
        Assert.False(await store.HasPermissionAsync(subject, scope with { LaboratoryId = Guid.NewGuid() }, LaboratoryPermission.Read, default));
        Assert.False(await store.HasPermissionAsync(subject, scope, (LaboratoryPermission)99, default));
    }

    [SqlServerFact]
    public async Task A_revoked_grant_no_longer_authorises()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();
        await Grant(time, subject, scope, actor);
        Assert.True(await Store(time).HasPermissionAsync(subject, scope, LaboratoryPermission.Read, default));

        Assert.True(await Service(time).RevokeAsync(new RevokeMembership(subject, scope, LaboratoryPermission.Read, actor, "synthetic-approval-2", "revoke"), default));

        Assert.False(await Store(time).HasPermissionAsync(subject, scope, LaboratoryPermission.Read, default));
    }

    [SqlServerFact]
    public async Task A_grant_stops_authorising_when_it_expires_and_is_not_valid_before_it_starts()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();
        await Service(time).GrantAsync(new GrantMembership(subject, scope, LaboratoryPermission.Read, Start.AddHours(1), actor, "synthetic-approval-1", "grant"), default);

        Assert.True(await Store(time).HasPermissionAsync(subject, scope, LaboratoryPermission.Read, default));
        Assert.False(await Store(new ManualTimeProvider(Start.AddMinutes(-1))).HasPermissionAsync(subject, scope, LaboratoryPermission.Read, default));
        time.Advance(TimeSpan.FromHours(1));
        Assert.False(await Store(time).HasPermissionAsync(subject, scope, LaboratoryPermission.Read, default));
    }

    [SqlServerFact]
    public async Task An_unreachable_database_makes_the_store_throw_unavailable()
    {
        var dropped = await SqlTestDatabase.CreateAsync();
        var context = dropped.CreateContext();
        await dropped.DisposeAsync();
        await using var _ = context;

        var error = await Assert.ThrowsAsync<AccessStoreUnavailableException>(() =>
            new SqlMembershipPermissionStore(context, new ManualTimeProvider(Start))
                .HasPermissionAsync(new AccessSubject(Guid.NewGuid(), Guid.NewGuid()), new LaboratoryScope(Guid.NewGuid(), Guid.NewGuid()), LaboratoryPermission.Read, default));

        Assert.Null(error.InnerException);
    }

    [SqlServerFact]
    public async Task Granting_writes_the_current_row_and_one_event_with_actor_reason_and_correlation()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();

        await Service(time).GrantAsync(new GrantMembership(subject, scope, LaboratoryPermission.Read, null, actor, "synthetic-approval-1", "grant-correlation"), default);

        await using var context = Database.CreateContext();
        var grant = await context.MembershipGrants.SingleAsync(row => row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId);
        Assert.Equal((scope.OrganisationId, scope.LaboratoryId, 0), (grant.OrganisationId, grant.LaboratoryId, grant.Permission));
        Assert.Equal((Start, null, null), (grant.ValidFromUtc, grant.ValidUntilUtc, grant.RevokedAtUtc));
        var entry = await context.MembershipGrantEvents.SingleAsync(row => row.GrantId == grant.Id);
        Assert.Equal(MembershipEventAction.Granted, entry.Action);
        Assert.Equal(Start, entry.OccurredAtUtc);
        Assert.Equal((actor.TenantId, actor.ObjectId), (entry.ActorTenantId, entry.ActorObjectId));
        Assert.Equal(("synthetic-approval-1", "grant-correlation"), (entry.Reason, entry.CorrelationId));
        Assert.Equal((subject.TenantId, subject.ObjectId, scope.OrganisationId, scope.LaboratoryId), (entry.TenantId, entry.ObjectId, entry.OrganisationId, entry.LaboratoryId));
    }

    [SqlServerFact]
    public async Task A_failing_event_insert_leaves_no_grant_row()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();

        await Assert.ThrowsAsync<DbUpdateException>(() => Service(time).GrantAsync(
            new GrantMembership(subject, scope, LaboratoryPermission.Read, null, actor, new string('r', 257), "grant"), default));

        await using var context = Database.CreateContext();
        Assert.False(await context.MembershipGrants.AnyAsync(row => row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId));
        Assert.False(await context.MembershipGrantEvents.AnyAsync(row => row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId));
        Assert.False(await Store(time).HasPermissionAsync(subject, scope, LaboratoryPermission.Read, default));
    }

    [SqlServerFact]
    public async Task Revoking_sets_the_time_appends_a_revoked_event_and_the_key_can_be_granted_again()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();
        var revoker = new AccessSubject(subject.TenantId, Guid.NewGuid());
        await Grant(time, subject, scope, actor);
        time.Advance(TimeSpan.FromDays(1));

        Assert.True(await Service(time).RevokeAsync(new RevokeMembership(subject, scope, LaboratoryPermission.Read, revoker, "synthetic-approval-2", "revoke-correlation"), default));
        Assert.False(await Service(time).RevokeAsync(new RevokeMembership(subject, scope, LaboratoryPermission.Read, revoker, "synthetic-approval-3", "again"), default));
        time.Advance(TimeSpan.FromDays(1));
        await Grant(time, subject, scope, actor);

        await using var context = Database.CreateContext();
        var grants = await context.MembershipGrants.Where(row => row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId)
            .OrderBy(row => row.ValidFromUtc).ToListAsync();
        Assert.Equal(2, grants.Count);
        Assert.Equal(Start.AddDays(1), grants[0].RevokedAtUtc);
        Assert.Null(grants[1].RevokedAtUtc);
        var events = await context.MembershipGrantEvents.Where(row => row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId)
            .OrderBy(row => row.OccurredAtUtc).ToListAsync();
        Assert.Equal(new[] { MembershipEventAction.Granted, MembershipEventAction.Revoked, MembershipEventAction.Granted }, events.Select(row => row.Action));
        var revoked = events[1];
        Assert.Equal(grants[0].Id, revoked.GrantId);
        Assert.Equal(("synthetic-approval-2", "revoke-correlation"), (revoked.Reason, revoked.CorrelationId));
        Assert.Equal((revoker.TenantId, revoker.ObjectId), (revoked.ActorTenantId, revoked.ActorObjectId));
        Assert.True(await Store(time).HasPermissionAsync(subject, scope, LaboratoryPermission.Read, default));
    }

    [SqlServerFact]
    public async Task Revoking_a_key_without_an_active_grant_changes_nothing()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();

        Assert.False(await Service(time).RevokeAsync(new RevokeMembership(subject, scope, LaboratoryPermission.Read, actor, "synthetic-approval-2", "revoke"), default));

        await using var context = Database.CreateContext();
        Assert.False(await context.MembershipGrantEvents.AnyAsync(row => row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId));
    }

    [SqlServerFact]
    public async Task A_failing_revoke_event_insert_keeps_the_grant_active_and_adds_no_event()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();
        await Grant(time, subject, scope, actor);

        await Assert.ThrowsAsync<DbUpdateException>(() => Service(time).RevokeAsync(
            new RevokeMembership(subject, scope, LaboratoryPermission.Read, actor, new string('r', 257), "revoke"), default));

        Assert.True(await Store(time).HasPermissionAsync(subject, scope, LaboratoryPermission.Read, default));
        await using var context = Database.CreateContext();
        Assert.Equal(1, await context.MembershipGrantEvents.CountAsync(row => row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId));
    }

    [SqlServerFact]
    public async Task Concurrent_revokes_record_exactly_one_revoked_event()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();
        await Grant(time, subject, scope, actor);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(() => Service(time).RevokeAsync(
            new RevokeMembership(subject, scope, LaboratoryPermission.Read, actor, "synthetic-approval-2", $"revoke-{i}"), default))));

        Assert.Equal(1, results.Count(revoked => revoked));
        await using var context = Database.CreateContext();
        Assert.Equal(1, await context.MembershipGrantEvents.CountAsync(row =>
            row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId && row.Action == MembershipEventAction.Revoked));
    }

    [SqlServerFact]
    public async Task A_duplicate_active_grant_is_rejected_without_a_second_event()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();
        await Grant(time, subject, scope, actor);

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => Grant(time, subject, scope, actor));

        Assert.IsType<SqlException>(error.InnerException);
        await using var context = Database.CreateContext();
        Assert.Equal(1, await context.MembershipGrants.CountAsync(row => row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId));
        Assert.Equal(1, await context.MembershipGrantEvents.CountAsync(row => row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId));
    }

    [SqlServerFact]
    public async Task The_app_role_may_only_select_and_insert_events_and_the_cleanup_role_may_only_select_and_delete()
    {
        var time = new ManualTimeProvider(Start);
        var (subject, scope, actor) = NewKey();
        await Grant(time, subject, scope, actor);
        Guid grantId;
        await using (var context = Database.CreateContext())
        {
            grantId = (await context.MembershipGrants.SingleAsync(row => row.TenantId == subject.TenantId && row.ObjectId == subject.ObjectId)).Id;
        }

        const string app = "probe_app";
        const string cleanup = "probe_cleanup";
        foreach (var (user, role) in new[] { (app, "clis_access_app"), (cleanup, "clis_access_cleanup") })
        {
            await Database.ExecuteAsync($"IF DATABASE_PRINCIPAL_ID('{user}') IS NULL CREATE USER [{user}] WITHOUT LOGIN;");
            await Database.ExecuteAsync($"ALTER ROLE [{role}] ADD MEMBER [{user}];");
        }

        try
        {
            // Grant table: SELECT, INSERT, UPDATE, DELETE; event table: SELECT, INSERT, UPDATE, DELETE; then ALTER and CREATE TABLE.
            Assert.Equal("1110-1100|00", await Permissions(app));
            Assert.Equal("1001-1001|00", await Permissions(cleanup));

            await AsUserAsync(app, $"""
                SELECT COUNT(*) FROM access.MembershipGrantEvent;
                INSERT access.MembershipGrantEvent (Id, GrantId, Action, OccurredAtUtc, TenantId, ObjectId, OrganisationId, LaboratoryId, Permission, ActorTenantId, ActorObjectId, Reason, CorrelationId)
                VALUES (NEWID(), '{grantId}', 1, SYSDATETIMEOFFSET(), NEWID(), NEWID(), NEWID(), NEWID(), 0, NEWID(), NEWID(), 'synthetic-approval-1', 'probe');
                UPDATE access.MembershipGrant SET RevokedAtUtc = SYSDATETIMEOFFSET() WHERE 1 = 0;
                """);
            foreach (var denied in new[]
            {
                "UPDATE access.MembershipGrantEvent SET Reason = 'tampered' WHERE 1 = 0;",
                "DELETE FROM access.MembershipGrantEvent WHERE 1 = 0;",
                "DELETE FROM access.MembershipGrant WHERE 1 = 0;"
            })
            {
                var error = await Assert.ThrowsAsync<SqlException>(() => AsUserAsync(app, denied));
                Assert.Equal(PermissionDenied, error.Number);
            }

            // Schema changes are refused too; SQL Server reports a missing ALTER right as 1088 rather than 229.
            var alter = await Assert.ThrowsAsync<SqlException>(() => AsUserAsync(app, "ALTER TABLE access.MembershipGrantEvent ADD Extra int NULL;"));
            Assert.Contains(alter.Number, new[] { PermissionDenied, 1088 });

            await AsUserAsync(cleanup, "SELECT COUNT(*) FROM access.MembershipGrantEvent; DELETE FROM access.MembershipGrantEvent WHERE 1 = 0; DELETE FROM access.MembershipGrant WHERE 1 = 0;");
            foreach (var denied in new[]
            {
                $"INSERT access.MembershipGrantEvent (Id, GrantId, Action, OccurredAtUtc, TenantId, ObjectId, OrganisationId, LaboratoryId, Permission, ActorTenantId, ActorObjectId, Reason, CorrelationId) VALUES (NEWID(), '{grantId}', 1, SYSDATETIMEOFFSET(), NEWID(), NEWID(), NEWID(), NEWID(), 0, NEWID(), NEWID(), 'x', 'x');",
                "UPDATE access.MembershipGrantEvent SET Reason = 'tampered' WHERE 1 = 0;",
                "UPDATE access.MembershipGrant SET RevokedAtUtc = SYSDATETIMEOFFSET() WHERE 1 = 0;"
            })
            {
                var error = await Assert.ThrowsAsync<SqlException>(() => AsUserAsync(cleanup, denied));
                Assert.Equal(PermissionDenied, error.Number);
            }
        }
        finally
        {
            foreach (var user in new[] { app, cleanup })
            {
                await Database.ExecuteAsync($"IF DATABASE_PRINCIPAL_ID('{user}') IS NOT NULL DROP USER [{user}];");
            }
        }
    }

    private Task<string?> Permissions(string user) => Database.ScalarAsync<string>($"""
        EXECUTE AS USER = '{user}';
        SELECT CONCAT(
            HAS_PERMS_BY_NAME('access.MembershipGrant', 'OBJECT', 'SELECT'), HAS_PERMS_BY_NAME('access.MembershipGrant', 'OBJECT', 'INSERT'),
            HAS_PERMS_BY_NAME('access.MembershipGrant', 'OBJECT', 'UPDATE'), HAS_PERMS_BY_NAME('access.MembershipGrant', 'OBJECT', 'DELETE'),
            '-',
            HAS_PERMS_BY_NAME('access.MembershipGrantEvent', 'OBJECT', 'SELECT'), HAS_PERMS_BY_NAME('access.MembershipGrantEvent', 'OBJECT', 'INSERT'),
            HAS_PERMS_BY_NAME('access.MembershipGrantEvent', 'OBJECT', 'UPDATE'), HAS_PERMS_BY_NAME('access.MembershipGrantEvent', 'OBJECT', 'DELETE'),
            '|',
            HAS_PERMS_BY_NAME('access.MembershipGrant', 'OBJECT', 'ALTER'), HAS_PERMS_BY_NAME('access.MembershipGrantEvent', 'OBJECT', 'ALTER'));
        REVERT;
        """);

    /// <summary>Runs a statement as a contained user and always reverts, so a denial cannot leave an impersonated pooled connection behind.</summary>
    private Task AsUserAsync(string user, string sql) => Database.ExecuteAsync($"""
        EXECUTE AS USER = '{user}';
        BEGIN TRY
            {sql}
            REVERT;
        END TRY
        BEGIN CATCH
            REVERT;
            THROW;
        END CATCH
        """);

    private static (AccessSubject Subject, LaboratoryScope Scope, AccessSubject Actor) NewKey()
    {
        var tenant = Guid.NewGuid();
        return (new AccessSubject(tenant, Guid.NewGuid()), new LaboratoryScope(Guid.NewGuid(), Guid.NewGuid()), new AccessSubject(tenant, Guid.NewGuid()));
    }

    private MembershipGrantService Service(TimeProvider time) => new(Database.CreateContext(), time);

    private SqlMembershipPermissionStore Store(TimeProvider time) => new(Database.CreateContext(), time);

    private Task Grant(TimeProvider time, AccessSubject subject, LaboratoryScope scope, AccessSubject actor) =>
        Service(time).GrantAsync(new GrantMembership(subject, scope, LaboratoryPermission.Read, null, actor, "synthetic-approval-1", "grant"), default);
}

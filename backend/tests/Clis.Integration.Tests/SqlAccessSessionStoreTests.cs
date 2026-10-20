using System.Security.Cryptography;
using System.Text;
using Clis.Application.Access;
using Clis.Infrastructure.Access;
using Clis.Infrastructure.Persistence.Access;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Clis.Integration.Tests;

public sealed class SqlAccessSessionStoreTests(SqlDatabaseFixture fixture) : IClassFixture<SqlDatabaseFixture>
{
    private const string Token = "synthetic-delegated-access-token";
    private static readonly LocalKeyWrapper Wrapper = new();

    private SqlTestDatabase Database => fixture.Database
        ?? throw new InvalidOperationException("The SQL test database is only available when CLIS_SQL_TESTS=required.");

    [SqlServerFact]
    public async Task Claim_is_granted_exactly_once_across_independent_instances()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        for (var round = 0; round < 5; round++)
        {
            var digest = NewDigest();
            await Store(time).CreateTransactionAsync(new NewSignInTransaction(digest, "state", "nonce", "verifier"), default);

            var results = await Simultaneously(Enumerable.Range(0, 8).Select(_ => Store(time))
                .Select<SqlAccessSessionStore, Func<Task<ClaimedSignInTransaction?>>>(store =>
                    () => store.ClaimTransactionAsync(digest, default)).ToArray());

            var winner = Assert.Single(results, result => result is not null);
            Assert.Equal(("state", "nonce", "verifier"), (winner!.State, winner.Nonce, winner.CodeVerifier));
        }
    }

    [SqlServerFact]
    public async Task Creating_a_duplicate_transaction_is_refused_and_keeps_the_original()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var digest = NewDigest();

        Assert.True(await store.CreateTransactionAsync(new NewSignInTransaction(digest, "first", "n", "v"), default));
        Assert.False(await store.CreateTransactionAsync(new NewSignInTransaction(digest, "second", "n", "v"), default));

        Assert.Equal("first", (await store.ClaimTransactionAsync(digest, default))!.State);
    }

    [SqlServerFact]
    public async Task A_duplicate_created_through_another_instance_is_refused_and_keeps_the_original()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var digest = NewDigest();

        Assert.True(await Store(time).CreateTransactionAsync(new NewSignInTransaction(digest, "first", "n", "v"), default));
        Assert.False(await Store(time).CreateTransactionAsync(new NewSignInTransaction(digest, "second", "n", "v"), default));

        Assert.Equal("first", (await Store(time).ClaimTransactionAsync(digest, default))!.State);
    }

    [SqlServerFact]
    public async Task One_store_instance_serves_a_whole_sign_in_lifecycle_without_stale_tracked_state()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var (first, firstSession) = (NewDigest(), NewDigest());
        var (second, secondSession) = (NewDigest(), NewDigest());

        Assert.True(await store.CreateTransactionAsync(new NewSignInTransaction(first, "s1", "n1", "v1"), default));
        Assert.False(await store.CreateTransactionAsync(new NewSignInTransaction(first, "dup", "n", "v"), default));
        Assert.Equal("s1", (await store.ClaimTransactionAsync(first, default))!.State);
        Assert.Null(await store.ClaimTransactionAsync(first, default));
        Assert.True(await store.CompleteSignInAsync(Completion(time, first, firstSession), default));
        Assert.False(await store.CompleteSignInAsync(Completion(time, first, firstSession), default));
        Assert.Equal(Token, (await store.GetSessionAsync(firstSession, default))!.AccessToken);

        Assert.True(await store.CreateTransactionAsync(new NewSignInTransaction(second, "s2", "n2", "v2"), default));
        Assert.Equal("s2", (await store.ClaimTransactionAsync(second, default))!.State);
        Assert.True(await store.CompleteSignInAsync(Completion(time, second, secondSession) with { PreviousSessionDigest = firstSession }, default));
        Assert.Null(await store.GetSessionAsync(firstSession, default));
        Assert.NotNull(await store.GetSessionAsync(secondSession, default));

        await store.CancelSignInAsync(second, default);
        Assert.Null(await store.GetSessionAsync(secondSession, default));
        await store.DeleteSessionAsync(secondSession, default);
        Assert.Null(await store.GetSessionAsync(secondSession, default));

        // A failed write on this instance leaves nothing tracked that could poison the next call.
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => Store(time, new FailingKeyWrapper()).CreateTransactionAsync(new NewSignInTransaction(NewDigest(), "s", "n", "v"), default));
        Assert.True(await store.CreateTransactionAsync(new NewSignInTransaction(NewDigest(), "s", "n", "v"), default));
    }

    [SqlServerFact]
    public async Task Secrets_are_ciphertext_at_rest_and_removed_on_completion()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var transaction = NewDigest();
        var session = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(transaction, "state-value", "nonce-value", "verifier-value"), default);

        var stored = await Database.ScalarAsync<byte[]>($"SELECT Ciphertext FROM access.SignInTransaction WHERE Digest = '{transaction}'");
        Assert.NotEmpty(stored!);
        foreach (var plaintext in new[] { "state-value", "nonce-value", "verifier-value" })
        {
            Assert.False(stored!.AsSpan().IndexOf(Encoding.UTF8.GetBytes(plaintext)) >= 0, "Transaction secret is stored in plaintext.");
        }

        Assert.Equal(12, await Database.ScalarAsync<int>($"SELECT DATALENGTH(Nonce) FROM access.SignInTransaction WHERE Digest = '{transaction}'"));
        Assert.Equal(16, await Database.ScalarAsync<int>($"SELECT DATALENGTH(Tag) FROM access.SignInTransaction WHERE Digest = '{transaction}'"));
        Assert.Equal("test-key-v1", await Database.ScalarAsync<string>($"SELECT KeyVersion FROM access.SignInTransaction WHERE Digest = '{transaction}'"));
        Assert.Equal(time.GetUtcNow() + AccessLifetimes.Transaction,
            await Database.ScalarAsync<DateTimeOffset>($"SELECT RetentionExpiresAtUtc FROM access.SignInTransaction WHERE Digest = '{transaction}'"));

        await store.ClaimTransactionAsync(transaction, default);
        Assert.True(await store.CompleteSignInAsync(Completion(time, transaction, session), default));

        Assert.Null(await Database.ScalarAsync<byte[]>($"SELECT Ciphertext FROM access.SignInTransaction WHERE Digest = '{transaction}'"));
        Assert.Null(await Database.ScalarAsync<byte[]>($"SELECT WrappedKey FROM access.SignInTransaction WHERE Digest = '{transaction}'"));
        Assert.Equal(session, await Database.ScalarAsync<string>($"SELECT SessionDigest FROM access.SignInTransaction WHERE Digest = '{transaction}'"));
        Assert.Equal(time.GetUtcNow() + AccessLifetimes.Session,
            await Database.ScalarAsync<DateTimeOffset>($"SELECT RetentionExpiresAtUtc FROM access.SignInTransaction WHERE Digest = '{transaction}'"));

        var sessionCipher = await Database.ScalarAsync<byte[]>($"SELECT Ciphertext FROM access.SessionRecord WHERE Digest = '{session}'");
        Assert.NotNull(sessionCipher);
        Assert.False(sessionCipher.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Token)) >= 0, "Access token is stored in plaintext.");
        Assert.Equal(Token.Length, sessionCipher.Length);

        var read = await store.GetSessionAsync(session, default);
        Assert.Equal((Subject, Token), (read!.Subject, read.AccessToken));
    }

    [SqlServerFact]
    public async Task Completion_requires_a_current_claimed_transaction_and_succeeds_once()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var transaction = NewDigest();
        var session = NewDigest();
        var second = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);

        Assert.False(await store.CompleteSignInAsync(Completion(time, transaction, session), default)); // not claimed
        await store.ClaimTransactionAsync(transaction, default);
        Assert.True(await store.CompleteSignInAsync(Completion(time, transaction, session), default));
        Assert.False(await store.CompleteSignInAsync(Completion(time, transaction, second), default));
        Assert.Null(await store.GetSessionAsync(second, default));
    }

    [SqlServerFact]
    public async Task A_transaction_expiring_during_redemption_cannot_complete()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var transaction = NewDigest();
        var session = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(transaction, default);
        time.Advance(AccessLifetimes.Transaction + TimeSpan.FromSeconds(1));

        Assert.False(await store.CompleteSignInAsync(Completion(time, transaction, session), default));
        Assert.Null(await store.ClaimTransactionAsync(transaction, default));
        Assert.Null(await store.GetSessionAsync(session, default));
    }

    [SqlServerFact]
    public async Task An_expired_pending_transaction_cannot_be_claimed()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var transaction = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);
        time.Advance(AccessLifetimes.Transaction);

        Assert.Null(await store.ClaimTransactionAsync(transaction, default));
    }

    [SqlServerFact]
    public async Task Cancellation_before_completion_blocks_it_and_after_completion_revokes_the_session()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var first = NewDigest();
        var firstSession = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(first, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(first, default);
        await store.CancelSignInAsync(first, default);
        Assert.False(await store.CompleteSignInAsync(Completion(time, first, firstSession), default));
        Assert.Null(await store.GetSessionAsync(firstSession, default));
        Assert.Null(await Database.ScalarAsync<byte[]>($"SELECT Ciphertext FROM access.SignInTransaction WHERE Digest = '{first}'"));

        var other = NewDigest();
        var otherSession = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(other, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(other, default);
        Assert.True(await store.CompleteSignInAsync(Completion(time, other, otherSession), default));
        Assert.NotNull(await store.GetSessionAsync(otherSession, default));
        await store.CancelSignInAsync(other, default);
        Assert.Null(await store.GetSessionAsync(otherSession, default));
        Assert.Null(await Database.ScalarAsync<byte[]>($"SELECT Ciphertext FROM access.SessionRecord WHERE Digest = '{otherSession}'"));
        await store.CancelSignInAsync(other, default); // idempotent
        await store.CancelSignInAsync(NewDigest(), default); // unknown digest reveals nothing
    }

    [SqlServerFact]
    public async Task Simultaneous_completion_and_cancellation_never_leave_a_usable_session()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        for (var attempt = 0; attempt < 25; attempt++)
        {
            var transaction = NewDigest();
            var session = NewDigest();
            await Store(time).CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);
            await Store(time).ClaimTransactionAsync(transaction, default);
            var completion = Completion(time, transaction, session);
            var completer = Store(time);
            var canceller = Store(time);

            await Simultaneously(
                () => completer.CompleteSignInAsync(completion, default),
                async () =>
                {
                    await canceller.CancelSignInAsync(transaction, default);
                    return false;
                });

            Assert.Null(await Store(time).GetSessionAsync(session, default));
        }
    }

    [SqlServerFact]
    public async Task A_cancellation_waiting_on_an_in_flight_completion_revokes_the_committed_session()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var transaction = NewDigest();
        var session = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(transaction, default);

        // Hold the transaction row exactly as an in-flight completion does, then delay the commit.
        await using var connection = Database.OpenRaw();
        await connection.OpenAsync();
        await using var inFlight = (SqlTransaction)await connection.BeginTransactionAsync();
        await using (var command = new SqlCommand($"""
            UPDATE access.SignInTransaction SET Status = 2, SessionDigest = '{session}', Ciphertext = NULL, Nonce = NULL,
                Tag = NULL, WrappedKey = NULL, KeyVersion = NULL WHERE Digest = '{transaction}';
            INSERT access.SessionRecord (Digest, TenantId, ObjectId, CreatedAtUtc, ExpiresAtUtc, Ciphertext, Nonce, Tag, WrappedKey, KeyVersion)
            VALUES ('{session}', NEWID(), NEWID(), SYSDATETIMEOFFSET(), DATEADD(minute, 15, SYSDATETIMEOFFSET()), 0x01, 0x02, 0x03, 0x04, 'k');
            """, connection, inFlight))
        {
            await command.ExecuteNonQueryAsync();
        }

        var cancellation = Task.Run(() => Store(time).CancelSignInAsync(transaction, default));
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.False(cancellation.IsCompleted, "Cancellation must wait for the in-flight completion, not overwrite it.");

        await inFlight.CommitAsync();
        await cancellation;

        Assert.NotNull(await Database.ScalarAsync<DateTimeOffset?>($"SELECT RevokedAtUtc FROM access.SessionRecord WHERE Digest = '{session}'"));
        Assert.Null(await Database.ScalarAsync<byte[]>($"SELECT Ciphertext FROM access.SessionRecord WHERE Digest = '{session}'"));
        Assert.Equal(2, await Database.ScalarAsync<byte>($"SELECT Status FROM access.SignInTransaction WHERE Digest = '{transaction}'"));
        Assert.Null(await store.GetSessionAsync(session, default));
    }

    [SqlServerFact]
    public async Task Reauthentication_revokes_the_previous_session_in_the_same_transaction()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var transaction = NewDigest();
        var session = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(transaction, default);
        await store.CompleteSignInAsync(Completion(time, transaction, session), default);

        var next = NewDigest();
        var nextSession = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(next, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(next, default);
        Assert.True(await store.CompleteSignInAsync(Completion(time, next, nextSession) with { PreviousSessionDigest = session }, default));

        Assert.Null(await store.GetSessionAsync(session, default));
        Assert.NotNull(await store.GetSessionAsync(nextSession, default));
        Assert.Null(await Database.ScalarAsync<byte[]>($"SELECT Ciphertext FROM access.SessionRecord WHERE Digest = '{session}'"));
        Assert.Null(await Database.ScalarAsync<Guid?>($"SELECT ObjectId FROM access.SessionRecord WHERE Digest = '{session}'"));
    }

    [SqlServerFact]
    public async Task A_failed_completion_rolls_back_the_transaction_and_previous_session_revocation()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var activeTransaction = NewDigest();
        var active = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(activeTransaction, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(activeTransaction, default);
        await store.CompleteSignInAsync(Completion(time, activeTransaction, active), default);

        var transaction = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(transaction, default);

        // Reusing an existing session digest makes the final insert fail after earlier statements ran.
        var logs = new CapturingLogger();
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() =>
            Store(time, logger: logs).CompleteSignInAsync(Completion(time, transaction, active) with { PreviousSessionDigest = active }, default));

        var logged = Assert.Single(logs.Messages);
        Assert.Contains("complete", logged);
        Assert.DoesNotContain(Token, logged);
        Assert.DoesNotContain(transaction, logged);
        Assert.DoesNotContain(active, logged);

        Assert.Equal(1, await Database.ScalarAsync<byte>($"SELECT Status FROM access.SignInTransaction WHERE Digest = '{transaction}'"));
        Assert.NotNull(await Database.ScalarAsync<byte[]>($"SELECT Ciphertext FROM access.SignInTransaction WHERE Digest = '{transaction}'"));
        Assert.NotNull(await store.GetSessionAsync(active, default));
        Assert.Equal(1, await Database.ScalarAsync<int>($"SELECT COUNT(*) FROM access.SessionRecord WHERE Digest = '{active}' AND RevokedAtUtc IS NULL"));
    }

    [SqlServerFact]
    public async Task Expired_and_deleted_sessions_read_as_signed_out()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var transaction = NewDigest();
        var session = NewDigest();
        await store.CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(transaction, default);
        await store.CompleteSignInAsync(Completion(time, transaction, session), default);
        time.Advance(AccessLifetimes.Session - TimeSpan.FromSeconds(1));
        Assert.NotNull(await store.GetSessionAsync(session, default));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(await store.GetSessionAsync(session, default));

        var fresh = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var next = NewDigest();
        var nextSession = NewDigest();
        var freshStore = Store(fresh);
        await freshStore.CreateTransactionAsync(new NewSignInTransaction(next, "s", "n", "v"), default);
        await freshStore.ClaimTransactionAsync(next, default);
        await freshStore.CompleteSignInAsync(Completion(fresh, next, nextSession), default);
        await freshStore.DeleteSessionAsync(nextSession, default);
        Assert.Null(await freshStore.GetSessionAsync(nextSession, default));
        await freshStore.DeleteSessionAsync(nextSession, default); // idempotent
        await freshStore.DeleteSessionAsync(NewDigest(), default); // unknown digest reveals nothing
    }

    [SqlServerFact]
    public async Task An_unusable_key_service_reports_unavailable_and_creates_no_session()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var healthy = Store(time);
        var transaction = NewDigest();
        var session = NewDigest();
        await healthy.CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);
        await healthy.ClaimTransactionAsync(transaction, default);

        var broken = Store(time, new FailingKeyWrapper());
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => broken.CompleteSignInAsync(Completion(time, transaction, session), default));
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => broken.CreateTransactionAsync(new NewSignInTransaction(NewDigest(), "s", "n", "v"), default));
        Assert.Null(await healthy.GetSessionAsync(session, default));

        // Nothing was committed, so the claimed transaction still completes once the key service recovers.
        Assert.True(await healthy.CompleteSignInAsync(Completion(time, transaction, session), default));
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => broken.GetSessionAsync(session, default));

        // An unreadable claimed transaction is consumed; it is never returned and cannot be claimed again.
        var consumed = NewDigest();
        await healthy.CreateTransactionAsync(new NewSignInTransaction(consumed, "s", "n", "v"), default);
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => broken.ClaimTransactionAsync(consumed, default));
        Assert.Null(await healthy.ClaimTransactionAsync(consumed, default));
    }

    [SqlServerFact]
    public async Task A_session_whose_key_cannot_be_unwrapped_or_was_moved_between_rows_is_never_returned()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(time);
        var (firstTransaction, first) = (NewDigest(), NewDigest());
        var (secondTransaction, second) = (NewDigest(), NewDigest());
        foreach (var (transaction, session) in new[] { (firstTransaction, first), (secondTransaction, second) })
        {
            await store.CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);
            await store.ClaimTransactionAsync(transaction, default);
            await store.CompleteSignInAsync(Completion(time, transaction, session), default);
        }

        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => Store(time, new LocalKeyWrapper()).GetSessionAsync(first, default));

        await Database.ExecuteAsync($"""
            UPDATE target SET Ciphertext = source.Ciphertext, Nonce = source.Nonce, Tag = source.Tag,
                WrappedKey = source.WrappedKey, KeyVersion = source.KeyVersion
            FROM access.SessionRecord AS target CROSS JOIN access.SessionRecord AS source
            WHERE target.Digest = '{second}' AND source.Digest = '{first}';
            """);
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => store.GetSessionAsync(second, default));
        Assert.NotNull(await store.GetSessionAsync(first, default));
    }

    [SqlServerFact]
    public async Task The_migration_creates_the_access_schema_and_a_least_privilege_role()
    {
        await using (var context = Database.CreateContext())
        {
            await context.Database.MigrateAsync(); // idempotent
        }

        Assert.Equal(2, await Database.ScalarAsync<int>("""
            SELECT COUNT(*) FROM sys.tables AS t JOIN sys.schemas AS s ON s.schema_id = t.schema_id
            WHERE s.name = 'access' AND t.name IN ('SignInTransaction', 'SessionRecord')
            """));
        Assert.Equal(1, await Database.ScalarAsync<int>("SELECT COUNT(*) FROM sys.database_principals WHERE name = 'clis_access_app' AND type = 'R'"));

        await Database.ExecuteAsync("IF DATABASE_PRINCIPAL_ID('clis_role_probe') IS NULL CREATE USER [clis_role_probe] WITHOUT LOGIN;");
        try
        {
            await Database.ExecuteAsync("ALTER ROLE [clis_access_app] ADD MEMBER [clis_role_probe];");
            var grants = await Database.ScalarAsync<string>("""
                EXECUTE AS USER = 'clis_role_probe';
                SELECT CONCAT(
                    HAS_PERMS_BY_NAME('access.SessionRecord', 'OBJECT', 'SELECT'),
                    HAS_PERMS_BY_NAME('access.SessionRecord', 'OBJECT', 'INSERT'),
                    HAS_PERMS_BY_NAME('access.SessionRecord', 'OBJECT', 'UPDATE'),
                    HAS_PERMS_BY_NAME('access.SignInTransaction', 'OBJECT', 'DELETE'),
                    '|',
                    HAS_PERMS_BY_NAME('access.SessionRecord', 'OBJECT', 'ALTER'),
                    HAS_PERMS_BY_NAME('dbo.__EFMigrationsHistory', 'OBJECT', 'SELECT'),
                    HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'CREATE TABLE'));
                REVERT;
                """);
            Assert.Equal("1111|000", grants);
        }
        finally
        {
            await Database.ExecuteAsync("IF DATABASE_PRINCIPAL_ID('clis_role_probe') IS NOT NULL DROP USER [clis_role_probe];");
        }
    }

    private static readonly AccessSubject Subject = new(Guid.NewGuid(), Guid.NewGuid());

    private static string NewDigest() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    private static SignInCompletion Completion(ManualTimeProvider time, string transaction, string session) =>
        new(transaction, session, null, Subject, Token, time.GetUtcNow() + AccessLifetimes.Session);

    private SqlAccessSessionStore Store(TimeProvider time, IKeyWrapper? wrapper = null, ILogger<SqlAccessSessionStore>? logger = null) =>
        new(Database.CreateContext(), new EnvelopeSecretProtector(wrapper ?? Wrapper), time, logger ?? NullLogger<SqlAccessSessionStore>.Instance);

    /// <summary>Starts every operation at once on warm connections so that they genuinely contend.</summary>
    private static async Task<T[]> Simultaneously<T>(params Func<Task<T>>[] operations)
    {
        var gate = new TaskCompletionSource();
        var started = 0;
        var tasks = operations.Select(operation => Task.Run(async () =>
        {
            Interlocked.Increment(ref started);
            await gate.Task;
            return await operation();
        })).ToArray();
        while (Volatile.Read(ref started) < operations.Length) await Task.Delay(5);
        gate.SetResult();
        return await Task.WhenAll(tasks);
    }

    private sealed class CapturingLogger : ILogger<SqlAccessSessionStore>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception) + exception?.Message);
    }

    private sealed class FailingKeyWrapper : IKeyWrapper
    {
        public Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken) => throw new InvalidOperationException("synthetic");
        public Task<byte[]> UnwrapAsync(WrappedKey key, CancellationToken cancellationToken) => throw new InvalidOperationException("synthetic");
    }

    /// <summary>Test-only wrapper holding the key-encryption key in process memory. Never register outside tests.</summary>
    private sealed class LocalKeyWrapper : IKeyWrapper
    {
        private readonly byte[] kek = RandomNumberGenerator.GetBytes(32);

        public Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken)
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var cipher = new byte[dataKey.Length];
            var tag = new byte[16];
            using var aes = new AesGcm(kek, 16);
            aes.Encrypt(nonce, dataKey, cipher, tag);
            return Task.FromResult(new WrappedKey([.. nonce, .. tag, .. cipher], "test-key-v1"));
        }

        public Task<byte[]> UnwrapAsync(WrappedKey key, CancellationToken cancellationToken)
        {
            var plain = new byte[key.Value.Length - 28];
            using var aes = new AesGcm(kek, 16);
            aes.Decrypt(key.Value[..12], key.Value[28..], key.Value[12..28], plain);
            return Task.FromResult(plain);
        }
    }
}

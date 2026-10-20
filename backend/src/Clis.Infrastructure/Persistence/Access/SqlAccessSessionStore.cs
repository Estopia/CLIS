using System.Text;
using System.Text.Json;
using Clis.Application.Access;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Clis.Infrastructure.Persistence.Access;

public sealed class SqlAccessSessionStore(
    ClisDbContext db, ISecretProtector protector, TimeProvider time, ILogger<SqlAccessSessionStore> logger) : IAccessSessionStore
{
    private const int DuplicateKeyConstraint = 2627;
    private const int DuplicateKeyUniqueIndex = 2601;

    private sealed record TransactionSecrets(string State, string Nonce, string CodeVerifier);

    private static string TransactionPurpose(string digest) => $"access.transaction|{digest}|v1";

    // The subject is bound in, so a row whose tenant or object columns were altered cannot be decrypted.
    private static string SessionPurpose(string digest, Guid tenantId, Guid objectId) => $"access.session|{digest}|{tenantId:D}|{objectId:D}|v1";

    public Task<bool> CreateTransactionAsync(NewSignInTransaction transaction, CancellationToken cancellationToken) =>
        Guard("create", async () =>
        {
            var now = time.GetUtcNow();
            var plaintext = JsonSerializer.SerializeToUtf8Bytes(new TransactionSecrets(transaction.State, transaction.Nonce, transaction.CodeVerifier));
            var secret = await protector.ProtectAsync(plaintext, TransactionPurpose(transaction.Digest), cancellationToken);
            db.SignInTransactions.Add(new SignInTransactionRow
            {
                Digest = transaction.Digest,
                Status = SignInTransactionStatus.Pending,
                CreatedAtUtc = now,
                ExpiresAtUtc = now + AccessLifetimes.Transaction,
                RetentionExpiresAtUtc = now + AccessLifetimes.Transaction,
                Ciphertext = secret.Ciphertext,
                Nonce = secret.Nonce,
                Tag = secret.Tag,
                WrappedKey = secret.WrappedKey.Value,
                KeyVersion = secret.WrappedKey.KeyVersion
            });
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: DuplicateKeyConstraint or DuplicateKeyUniqueIndex })
            {
                // A repeated create for the same digest is a conflict, not an outage; any other failure is not.
                return false;
            }
        });

    public Task<ClaimedSignInTransaction?> ClaimTransactionAsync(string transactionDigest, CancellationToken cancellationToken) =>
        Guard<ClaimedSignInTransaction?>("claim", async () =>
        {
            var now = time.GetUtcNow();
            // The single conditional update is the claim: exactly one caller can move Pending to Claimed.
            var claimed = await db.SignInTransactions
                .Where(row => row.Digest == transactionDigest && row.Status == SignInTransactionStatus.Pending && row.ExpiresAtUtc > now)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Status, SignInTransactionStatus.Claimed), cancellationToken);
            if (claimed != 1)
            {
                return null;
            }

            var row = await db.SignInTransactions.AsNoTracking().SingleAsync(item => item.Digest == transactionDigest, cancellationToken);
            if (row.Ciphertext is null || row.Nonce is null || row.Tag is null || row.WrappedKey is null || row.KeyVersion is null)
            {
                return null;
            }

            var plaintext = await protector.UnprotectAsync(
                new ProtectedSecret(row.Ciphertext, row.Nonce, row.Tag, new WrappedKey(row.WrappedKey, row.KeyVersion)),
                TransactionPurpose(transactionDigest), cancellationToken);
            var secrets = JsonSerializer.Deserialize<TransactionSecrets>(plaintext) ?? throw new AccessStoreUnavailableException();
            return new ClaimedSignInTransaction(secrets.State, secrets.Nonce, secrets.CodeVerifier, row.CreatedAtUtc, row.ExpiresAtUtc);
        });

    public Task<bool> CompleteSignInAsync(SignInCompletion completion, CancellationToken cancellationToken) =>
        Guard("complete", async () =>
        {
            var secret = await protector.ProtectAsync(Encoding.UTF8.GetBytes(completion.AccessToken),
                SessionPurpose(completion.SessionDigest, completion.Subject.TenantId, completion.Subject.ObjectId), cancellationToken);
            var now = time.GetUtcNow();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // The conditional update takes the row lock; a racing cancellation waits and then sees Completed.
            var completed = await db.SignInTransactions
                .Where(row => row.Digest == completion.TransactionDigest && row.Status == SignInTransactionStatus.Claimed && row.ExpiresAtUtc > now)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(row => row.Status, SignInTransactionStatus.Completed)
                    .SetProperty(row => row.SessionDigest, completion.SessionDigest)
                    .SetProperty(row => row.RetentionExpiresAtUtc, completion.ExpiresAt)
                    .SetProperty(row => row.Ciphertext, (byte[]?)null)
                    .SetProperty(row => row.Nonce, (byte[]?)null)
                    .SetProperty(row => row.Tag, (byte[]?)null)
                    .SetProperty(row => row.WrappedKey, (byte[]?)null)
                    .SetProperty(row => row.KeyVersion, (string?)null), cancellationToken);
            if (completed != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            if (completion.PreviousSessionDigest is not null)
            {
                await RevokeAsync(completion.PreviousSessionDigest, now, cancellationToken);
            }

            db.SessionRecords.Add(new SessionRecordRow
            {
                Digest = completion.SessionDigest,
                TenantId = completion.Subject.TenantId,
                ObjectId = completion.Subject.ObjectId,
                CreatedAtUtc = now,
                ExpiresAtUtc = completion.ExpiresAt,
                Ciphertext = secret.Ciphertext,
                Nonce = secret.Nonce,
                Tag = secret.Tag,
                WrappedKey = secret.WrappedKey.Value,
                KeyVersion = secret.WrappedKey.KeyVersion
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        });

    public Task CancelSignInAsync(string transactionDigest, CancellationToken cancellationToken) =>
        Guard("cancel", async () =>
        {
            var cancelled = await db.SignInTransactions
                .Where(row => row.Digest == transactionDigest &&
                    (row.Status == SignInTransactionStatus.Pending || row.Status == SignInTransactionStatus.Claimed))
                .ExecuteUpdateAsync(set => set
                    .SetProperty(row => row.Status, SignInTransactionStatus.Cancelled)
                    .SetProperty(row => row.Ciphertext, (byte[]?)null)
                    .SetProperty(row => row.Nonce, (byte[]?)null)
                    .SetProperty(row => row.Tag, (byte[]?)null)
                    .SetProperty(row => row.WrappedKey, (byte[]?)null)
                    .SetProperty(row => row.KeyVersion, (string?)null), cancellationToken);
            if (cancelled == 0)
            {
                // Already completed: the committed session is revoked through the transaction-to-session link.
                var sessionDigest = await db.SignInTransactions.AsNoTracking()
                    .Where(row => row.Digest == transactionDigest && row.Status == SignInTransactionStatus.Completed)
                    .Select(row => row.SessionDigest).SingleOrDefaultAsync(cancellationToken);
                if (sessionDigest is not null)
                {
                    await RevokeAsync(sessionDigest, time.GetUtcNow(), cancellationToken);
                }
            }

            return true;
        });

    public Task<StoredSession?> GetSessionAsync(string sessionDigest, CancellationToken cancellationToken) =>
        Guard<StoredSession?>("get", async () =>
        {
            var now = time.GetUtcNow();
            var row = await db.SessionRecords.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Digest == sessionDigest && item.RevokedAtUtc == null && item.ExpiresAtUtc > now, cancellationToken);
            if (row?.Ciphertext is null || row.Nonce is null || row.Tag is null || row.WrappedKey is null ||
                row.KeyVersion is null || row.TenantId is null || row.ObjectId is null)
            {
                return null;
            }

            var plaintext = await protector.UnprotectAsync(
                new ProtectedSecret(row.Ciphertext, row.Nonce, row.Tag, new WrappedKey(row.WrappedKey, row.KeyVersion)),
                SessionPurpose(sessionDigest, row.TenantId.Value, row.ObjectId.Value), cancellationToken);
            return new StoredSession(new AccessSubject(row.TenantId.Value, row.ObjectId.Value),
                Encoding.UTF8.GetString(plaintext), row.CreatedAtUtc, row.ExpiresAtUtc);
        });

    public Task DeleteSessionAsync(string sessionDigest, CancellationToken cancellationToken) =>
        Guard("delete", async () =>
        {
            await RevokeAsync(sessionDigest, time.GetUtcNow(), cancellationToken);
            return true;
        });

    private Task<int> RevokeAsync(string sessionDigest, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.SessionRecords.Where(row => row.Digest == sessionDigest && row.RevokedAtUtc == null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(row => row.RevokedAtUtc, now)
                .SetProperty(row => row.TenantId, (Guid?)null)
                .SetProperty(row => row.ObjectId, (Guid?)null)
                .SetProperty(row => row.Ciphertext, (byte[]?)null)
                .SetProperty(row => row.Nonce, (byte[]?)null)
                .SetProperty(row => row.Tag, (byte[]?)null)
                .SetProperty(row => row.WrappedKey, (byte[]?)null)
                .SetProperty(row => row.KeyVersion, (string?)null), cancellationToken);

    // Only the operation and exception type are logged: messages can carry connection details or values.
    private void LogFailure(string operation, Exception exception) =>
        logger.LogWarning("Access store operation {Operation} failed with {ExceptionType}.", operation, exception.GetType().Name);

    private async Task<T> Guard<T>(string operation, Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (AccessStoreUnavailableException exception)
        {
            LogFailure(operation, exception);
            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailure(operation, exception);
            throw new AccessStoreUnavailableException();
        }
        finally
        {
            // The scoped context serves many calls; tracked rows must not leak into the next one (identity conflicts, stale state).
            db.ChangeTracker.Clear();
        }
    }
}

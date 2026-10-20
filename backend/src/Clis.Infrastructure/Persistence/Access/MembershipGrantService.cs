using Clis.Application.Access;
using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence.Access;

/// <param name="Reason">An approval reference of at most 256 characters; never names, e-mail addresses or health data.</param>
public sealed record GrantMembership(AccessSubject Subject, LaboratoryScope Scope, LaboratoryPermission Permission,
    DateTimeOffset? ValidUntil, AccessSubject Actor, string Reason, string CorrelationId);

/// <param name="Reason">An approval reference of at most 256 characters; never names, e-mail addresses or health data.</param>
public sealed record RevokeMembership(AccessSubject Subject, LaboratoryScope Scope, LaboratoryPermission Permission,
    AccessSubject Actor, string Reason, string CorrelationId);

/// <summary>
/// The only writer of grants. Each change is one transaction that updates the current state and appends an event;
/// events are never updated or deleted here (only retention cleanup erases them, together with their grant).
/// </summary>
public sealed class MembershipGrantService(ClisDbContext db, TimeProvider time)
{
    public async Task GrantAsync(GrantMembership command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var grant = new MembershipGrantRow
        {
            Id = Guid.NewGuid(),
            TenantId = command.Subject.TenantId,
            ObjectId = command.Subject.ObjectId,
            OrganisationId = command.Scope.OrganisationId,
            LaboratoryId = command.Scope.LaboratoryId,
            Permission = (int)command.Permission,
            ValidFromUtc = now,
            ValidUntilUtc = command.ValidUntil
        };
        db.MembershipGrants.Add(grant);
        db.MembershipGrantEvents.Add(Event(grant, MembershipEventAction.Granted, command.Actor, command.Reason, command.CorrelationId, now));
        await db.SaveChangesAsync(cancellationToken); // one SaveChanges is one transaction
    }

    /// <summary>Returns false when there is no active grant for the key.</summary>
    public async Task<bool> RevokeAsync(RevokeMembership command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var grant = await db.MembershipGrants.AsNoTracking().SingleOrDefaultAsync(row =>
            row.TenantId == command.Subject.TenantId && row.ObjectId == command.Subject.ObjectId &&
            row.OrganisationId == command.Scope.OrganisationId && row.LaboratoryId == command.Scope.LaboratoryId &&
            row.Permission == (int)command.Permission && row.RevokedAtUtc == null, cancellationToken);
        if (grant is null)
        {
            return false;
        }

        // The conditional update decides a concurrent double revoke: only one caller changes the row and records an event.
        var revoked = await db.MembershipGrants.Where(row => row.Id == grant.Id && row.RevokedAtUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.RevokedAtUtc, now), cancellationToken);
        if (revoked != 1)
        {
            return false;
        }

        db.MembershipGrantEvents.Add(Event(grant, MembershipEventAction.Revoked, command.Actor, command.Reason, command.CorrelationId, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static MembershipGrantEventRow Event(MembershipGrantRow grant, MembershipEventAction action,
        AccessSubject actor, string reason, string correlationId, DateTimeOffset now) => new()
        {
            Id = Guid.NewGuid(),
            GrantId = grant.Id,
            Action = action,
            OccurredAtUtc = now,
            TenantId = grant.TenantId,
            ObjectId = grant.ObjectId,
            OrganisationId = grant.OrganisationId,
            LaboratoryId = grant.LaboratoryId,
            Permission = grant.Permission,
            ActorTenantId = actor.TenantId,
            ActorObjectId = actor.ObjectId,
            Reason = reason,
            CorrelationId = correlationId
        };
}

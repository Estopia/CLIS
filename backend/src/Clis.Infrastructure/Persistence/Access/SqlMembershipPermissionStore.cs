using Clis.Application.Access;
using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence.Access;

public sealed class SqlMembershipPermissionStore(ClisDbContext db, TimeProvider time) : IMembershipPermissionStore
{
    public async Task<bool> HasPermissionAsync(AccessSubject subject, LaboratoryScope scope,
        LaboratoryPermission permission, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        try
        {
            return await db.MembershipGrants.AsNoTracking().AnyAsync(grant =>
                grant.TenantId == subject.TenantId && grant.ObjectId == subject.ObjectId &&
                grant.OrganisationId == scope.OrganisationId && grant.LaboratoryId == scope.LaboratoryId &&
                grant.Permission == (int)permission &&
                grant.RevokedAtUtc == null &&
                grant.ValidFromUtc <= now && (grant.ValidUntilUtc == null || grant.ValidUntilUtc > now), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Never echo the cause: it can carry connection details. The caller treats an outage as denial.
            throw new AccessStoreUnavailableException();
        }
    }
}

namespace Clis.Application.Access;

public readonly record struct AccessSubject(Guid TenantId, Guid ObjectId);

public readonly record struct LaboratoryScope(Guid OrganisationId, Guid LaboratoryId);

public enum LaboratoryPermission
{
    Read
}

public interface IMembershipPermissionStore
{
    Task<bool> HasPermissionAsync(AccessSubject subject, LaboratoryScope scope,
        LaboratoryPermission permission, CancellationToken cancellationToken);
}

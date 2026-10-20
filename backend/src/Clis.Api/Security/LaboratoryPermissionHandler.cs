using Clis.Application.Access;
using Microsoft.AspNetCore.Authorization;

namespace Clis.Api.Security;

public sealed record LaboratoryPermissionRequirement(LaboratoryPermission Permission) : IAuthorizationRequirement;

public sealed class LaboratoryPermissionHandler(IMembershipPermissionStore memberships)
    : AuthorizationHandler<LaboratoryPermissionRequirement>
{
    public const string ReadPolicy = "laboratory.read";

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        LaboratoryPermissionRequirement requirement)
    {
        if (context.Resource is not HttpContext request || context.User.Identity?.IsAuthenticated != true ||
            !AccessControlRegistration.HasDelegatedScope(context.User) ||
            !Guid.TryParse(context.User.FindFirst("tid")?.Value, out var tenant) ||
            !Guid.TryParse(context.User.FindFirst("oid")?.Value, out var subject) ||
            !Guid.TryParse(request.Request.RouteValues["organisationId"]?.ToString(), out var organisation) ||
            !Guid.TryParse(request.Request.RouteValues["laboratoryId"]?.ToString(), out var laboratory) ||
            tenant == Guid.Empty || subject == Guid.Empty || organisation == Guid.Empty || laboratory == Guid.Empty)
        {
            return;
        }

        try
        {
            if (await memberships.HasPermissionAsync(new AccessSubject(tenant, subject),
                new LaboratoryScope(organisation, laboratory), requirement.Permission, request.RequestAborted))
            {
                context.Succeed(requirement);
            }
        }
        catch (AccessStoreUnavailableException)
        {
            // An outage denies: the requirement stays unmet. Other failures still surface as errors.
        }
    }
}

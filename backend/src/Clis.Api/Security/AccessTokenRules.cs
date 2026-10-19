using System.Security.Claims;
using Clis.Api.Configuration;
using Clis.Application.Access;

namespace Clis.Api.Security;

internal static class AccessTokenRules
{
    public static bool TryGetSubject(ClaimsPrincipal principal, AzureAdOptions identity, out AccessSubject subject)
    {
        subject = default;
        var tenants = principal.FindAll("tid").ToArray();
        var subjects = principal.FindAll("oid").ToArray();
        var callers = principal.FindAll("azp").ToArray();
        if (tenants.Length != 1 || !Guid.TryParse(tenants[0].Value, out var tenant) ||
            tenant != Guid.Parse(identity.TenantId) || subjects.Length != 1 ||
            !Guid.TryParse(subjects[0].Value, out var objectId) || objectId == Guid.Empty ||
            callers.Length != 1 || !Guid.TryParse(callers[0].Value, out var caller) ||
            !identity.AllowedClientIds.Any(clientId => Guid.Parse(clientId) == caller) ||
            principal.FindFirst("ver")?.Value != "2.0")
        {
            return false;
        }

        subject = new AccessSubject(tenant, objectId);
        return true;
    }
}

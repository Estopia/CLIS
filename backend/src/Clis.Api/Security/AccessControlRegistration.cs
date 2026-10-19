using System.Security.Claims;
using Clis.Api.Configuration;
using Clis.Application.Access;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Clis.Api.Security;

public static class AccessControlRegistration
{
    public const string DelegatedScope = "clis.access";

    internal static bool HasDelegatedScope(ClaimsPrincipal user) =>
        user.FindAll("scp").Any(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Contains(DelegatedScope, StringComparer.Ordinal));

    public static IServiceCollection AddClisAccessControl(this IServiceCollection services)
    {
        services.AddOptions<AzureAdOptions>()
            .BindConfiguration(AzureAdOptions.SectionName)
            .Validate(options => !options.Enabled ||
                (Guid.TryParse(options.TenantId, out var tenant) && tenant != Guid.Empty &&
                 Guid.TryParse(options.ClientId, out var client) && client != Guid.Empty &&
                 options.Audience == options.ClientId),
                "Enabled authentication requires a tenant ID, API client ID and matching v2 API audience.")
            .Validate(options => !options.Enabled ||
                (options.AllowedClientIds is { Length: > 0 } && options.AllowedClientIds.All(clientId =>
                    Guid.TryParse(clientId, out var approvedClient) && approvedClient != Guid.Empty)),
                "Enabled authentication requires explicit, valid allowed client IDs.")
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AzureAdOptions>>((jwt, settings) =>
            {
                var identity = settings.Value;
                jwt.MapInboundClaims = false;
                jwt.IncludeErrorDetails = false;
                jwt.SaveToken = false;
                jwt.RequireHttpsMetadata = true;
                if (!identity.Enabled)
                {
                    jwt.Events.OnMessageReceived = context =>
                    {
                        context.NoResult();
                        return Task.CompletedTask;
                    };
                    return;
                }

                jwt.Authority = $"https://login.microsoftonline.com/{identity.TenantId}/v2.0";
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Authority,
                    ValidAudience = identity.Audience,
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    RequireSignedTokens = true,
                    RequireExpirationTime = true,
                    IgnoreTrailingSlashWhenValidatingAudience = false,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256]
                };
                jwt.Events.OnTokenValidated = context =>
                {
                    var tenants = context.Principal?.FindAll("tid").ToArray() ?? [];
                    var subjects = context.Principal?.FindAll("oid").ToArray() ?? [];
                    var callers = context.Principal?.FindAll("azp").ToArray() ?? [];
                    if (tenants.Length != 1 || !Guid.TryParse(tenants[0].Value, out var tenant) ||
                        tenant != Guid.Parse(identity.TenantId) || subjects.Length != 1 ||
                        !Guid.TryParse(subjects[0].Value, out var subject) || subject == Guid.Empty ||
                        callers.Length != 1 || !Guid.TryParse(callers[0].Value, out var caller) ||
                        !identity.AllowedClientIds.Any(clientId => Guid.Parse(clientId) == caller) ||
                        context.Principal?.FindFirst("ver")?.Value != "2.0")
                    {
                        context.Fail("The access token does not identify an accepted tenant, subject and calling application.");
                    }
                    return Task.CompletedTask;
                };
            });

        var authenticatedUser = new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
            .RequireAssertion(context => HasDelegatedScope(context.User)).Build();
        services.AddAuthorizationBuilder().SetDefaultPolicy(authenticatedUser).SetFallbackPolicy(authenticatedUser)
            .AddPolicy(LaboratoryPermissionHandler.ReadPolicy, policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new LaboratoryPermissionRequirement(LaboratoryPermission.Read)));
        services.AddScoped<IAuthorizationHandler, LaboratoryPermissionHandler>();
        services.AddSingleton<IMembershipPermissionStore, UnavailableMembershipStore>();
        return services;
    }

    private sealed class UnavailableMembershipStore : IMembershipPermissionStore
    {
        public Task<bool> HasPermissionAsync(AccessSubject subject, LaboratoryScope scope,
            LaboratoryPermission permission, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(false);
        }
    }
}

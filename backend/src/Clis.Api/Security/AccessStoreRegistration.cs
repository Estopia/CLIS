using System.Security.Claims;
using System.Threading.RateLimiting;
using Clis.Api.Configuration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Clis.Api.Security;

public static class AccessStoreRegistration
{
    public const string WorkloadScheme = "BffWorkload";
    public const string Policy = "access-store.workload";
    public const string RateLimitPolicy = "access-store";

    internal static bool IsWorkload(ClaimsPrincipal user, AzureAdOptions azure, AccessStoreOptions store)
    {
        var tenants = user.FindAll("tid").ToArray();
        var callers = user.FindAll("azp").ToArray();
        return tenants.Length == 1 && Guid.TryParse(tenants[0].Value, out var tenant) &&
            tenant == Guid.Parse(azure.TenantId) &&
            callers.Length == 1 && Guid.TryParse(callers[0].Value, out var caller) &&
            store.WorkloadClientIds.Any(id => Guid.Parse(id) == caller) &&
            user.FindFirst("ver")?.Value == "2.0" &&
            !user.HasClaim(claim => claim.Type == "scp") &&
            user.FindAll("roles").Any(role => role.Value == AccessStoreOptions.RequiredRole);
    }

    public static IServiceCollection AddClisAccessStore(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<AccessStoreOptions>()
            .BindConfiguration(AccessStoreOptions.SectionName)
            .Validate<IOptions<AzureAdOptions>>((options, azure) => !options.Enabled ||
                (azure.Value.Enabled && options.PermitLimitPerMinute > 0 &&
                 options.WorkloadClientIds is { Length: > 0 } &&
                 options.WorkloadClientIds.All(id => Guid.TryParse(id, out var guid) && guid != Guid.Empty) &&
                 !options.WorkloadClientIds.Intersect(azure.Value.AllowedClientIds, StringComparer.OrdinalIgnoreCase).Any()),
                "Enabled access store requires enabled authentication and explicit, valid workload client IDs that are not approved user callers.")
            .ValidateOnStart();

        services.AddAuthentication().AddJwtBearer(WorkloadScheme, _ => { });
        services.AddOptions<JwtBearerOptions>(WorkloadScheme)
            .Configure<IOptions<AzureAdOptions>, IOptions<AccessStoreOptions>>((jwt, azure, store) =>
            {
                var identity = azure.Value;
                jwt.MapInboundClaims = false;
                jwt.IncludeErrorDetails = false;
                jwt.SaveToken = false;
                jwt.RequireHttpsMetadata = true;
                if (!identity.Enabled || !store.Value.Enabled)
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
                    if (context.Principal is null || !IsWorkload(context.Principal, identity, store.Value))
                    {
                        context.Fail("The access token does not identify the approved access-store workload.");
                    }

                    return Task.CompletedTask;
                };
            });

        services.AddAuthorizationBuilder().AddPolicy(Policy, policy => policy
            .AddAuthenticationSchemes(WorkloadScheme)
            .RequireAuthenticatedUser());

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst("azp")?.Value ?? "anonymous",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = context.RequestServices.GetRequiredService<IOptions<AccessStoreOptions>>().Value.PermitLimitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        });
        return services;
    }
}

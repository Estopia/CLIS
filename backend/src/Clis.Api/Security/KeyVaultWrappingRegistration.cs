using Clis.Application.Access;
using Clis.Infrastructure.Access;
using Clis.Infrastructure.Configuration;

namespace Clis.Api.Security;

public static class KeyVaultWrappingRegistration
{
    // Declared regions in EU member states; a declaration, not proof of residency.
    private static readonly HashSet<string> EuRegions = new(StringComparer.Ordinal)
    {
        "westeurope", "northeurope", "germanywestcentral", "francecentral", "swedencentral",
        "polandcentral", "italynorth", "spaincentral"
    };
    /// <summary>API only. This development gate does not authorise real-identity retention.</summary>
    public static IServiceCollection AddClisApiKeyWrapping(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var options = configuration.GetSection(KeyVaultWrappingOptions.SectionName).Get<KeyVaultWrappingOptions>() ?? new();
        if (!options.Enabled) return services;

        if (!options.SyntheticDevelopmentApproved || !(environment.IsDevelopment() || environment.IsEnvironment("Dev")) ||
            !EuRegions.Contains(options.VaultRegion) ||
            !KeyVaultKeyWrapper.IsValidKeyId(options.KeyId))
        {
            throw new InvalidOperationException(
                "Enabled Key Vault wrapping requires a Development or Dev environment, explicit synthetic-development approval, a declared EU vault region and a versioned Azure public-cloud key URI.");
        }

        if (services.Any(service => service.ServiceType == typeof(IKeyWrapper)))
        {
            throw new InvalidOperationException("Key Vault wrapping cannot replace an existing key wrapper.");
        }

        services.AddSingleton<IKeyWrapper>(_ => new KeyVaultKeyWrapper(new Uri(options.KeyId), options.UserAssignedClientId));
        return services;
    }
}

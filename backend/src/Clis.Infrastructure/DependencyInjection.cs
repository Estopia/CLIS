using Clis.Application.Access;
using Clis.Infrastructure.Access;
using Clis.Infrastructure.Configuration;
using Clis.Infrastructure.Persistence;
using Clis.Infrastructure.Persistence.Access;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Clis.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddClisInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var persistenceSection = configuration.GetSection(PersistenceOptions.SectionName);
        services.Configure<PersistenceOptions>(persistenceSection);
        services.Configure<ObservabilityOptions>(configuration.GetSection(ObservabilityOptions.SectionName));

        var persistenceEnabled = persistenceSection.Get<PersistenceOptions>()?.Enabled == true;
        var accessStoreEnabled = configuration.GetValue<bool>("AccessStore:Enabled");
        if (accessStoreEnabled && !persistenceEnabled)
        {
            throw new InvalidOperationException("Enabled access store requires enabled persistence.");
        }

        if (persistenceEnabled)
        {
            var connectionString = configuration.GetConnectionString("Clis");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("Enabled persistence requires ConnectionStrings:Clis.");
            }

            if (new SqlConnectionStringBuilder(connectionString).Encrypt == SqlConnectionEncryptOption.Optional)
            {
                throw new InvalidOperationException("Enabled persistence requires an encrypted SQL connection.");
            }

            services.AddDbContext<ClisDbContext>(options => options.UseSqlServer(connectionString));
            if (accessStoreEnabled)
            {
                services.TryAddSingleton(TimeProvider.System);
                services.AddOptions<AccessStoreStartupCheck>()
                    .Validate<IServiceProviderIsService>(
                        (_, check) => check.IsService(typeof(IKeyWrapper)),
                        "Enabled access store requires a registered key wrapper.")
                    .ValidateOnStart();
                services.AddScoped<ISecretProtector>(provider => new EnvelopeSecretProtector(provider.GetRequiredService<IKeyWrapper>()));
                services.RemoveAll<IAccessSessionStore>();
                services.AddScoped<IAccessSessionStore, SqlAccessSessionStore>();
            }
        }

        services.TryAddScoped<IAccessSessionStore, UnavailableAccessSessionStore>();
        return services;
    }

    /// <summary>Carrier for the startup-time dependency check of an enabled access store.</summary>
    private sealed class AccessStoreStartupCheck;
}

using Clis.Infrastructure.Configuration;
using Clis.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Clis.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddClisInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var persistenceSection = configuration.GetSection(PersistenceOptions.SectionName);
        services.Configure<PersistenceOptions>(persistenceSection);
        services.Configure<ObservabilityOptions>(configuration.GetSection(ObservabilityOptions.SectionName));

        if (persistenceSection.Get<PersistenceOptions>()?.Enabled == true)
        {
            var connectionString = configuration.GetConnectionString("Clis");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("Enabled persistence requires ConnectionStrings:Clis.");
            }

            services.AddDbContext<ClisDbContext>(options => options.UseSqlServer(connectionString));
        }

        return services;
    }
}

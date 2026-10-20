using Clis.Infrastructure;
using Clis.Infrastructure.Configuration;
using Clis.Worker.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Clis.Worker;

public static class WorkerHost
{
    /// <summary>
    /// Registers the Worker's services. The Worker deliberately has no key wrapper, secret protector or session store:
    /// it removes expired rows only and must never be able to unwrap session secrets.
    /// </summary>
    public static HostApplicationBuilder Configure(HostApplicationBuilder builder)
    {
        builder.Services.AddClisInfrastructure(builder.Configuration);
        builder.Services.Configure<MessagingOptions>(builder.Configuration.GetSection(MessagingOptions.SectionName));
        builder.Services.AddHostedService<WorkerService>();
        builder.Services.AddAccessCleanup(builder.Configuration);

        var observability = builder.Configuration.GetSection(ObservabilityOptions.SectionName).Get<ObservabilityOptions>() ?? new();
        if (observability.Enabled)
        {
            if (string.IsNullOrWhiteSpace(observability.ConnectionString))
            {
                throw new InvalidOperationException("Enabled observability requires Observability:ConnectionString.");
            }

            builder.Services.AddApplicationInsightsTelemetryWorkerService(options => options.ConnectionString = observability.ConnectionString);
        }

        return builder;
    }
}

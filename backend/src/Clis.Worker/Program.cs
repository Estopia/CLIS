using Clis.Infrastructure;
using Clis.Infrastructure.Configuration;
using Clis.Worker;
using Clis.Worker.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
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

await builder.Build().RunAsync();

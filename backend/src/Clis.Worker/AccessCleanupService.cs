using Clis.Infrastructure.Persistence;
using Clis.Infrastructure.Persistence.Access;
using Clis.Worker.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Clis.Worker;

/// <summary>One bounded cleanup batch, resolved per iteration so each run gets its own database context.</summary>
public interface IAccessCleanupOperation
{
    Task<int> RunAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);
}

internal sealed class SqlAccessCleanupOperation(ClisDbContext db, IOptions<AccessCleanupOptions> options) : IAccessCleanupOperation
{
    public Task<int> RunAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken) =>
        AccessCleanup.RunAsync(db, now, batchSize, options.Value.MembershipRetentionMonths, cancellationToken);
}

public static class AccessCleanupRegistration
{
    /// <summary>Registers expired-row cleanup only when persistence and the access store are both enabled.</summary>
    public static IServiceCollection AddAccessCleanup(this IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.GetValue<bool>("Persistence:Enabled") || !configuration.GetValue<bool>("AccessStore:Enabled"))
        {
            return services;
        }

        services.AddOptions<AccessCleanupOptions>()
            .Bind(configuration.GetSection(AccessCleanupOptions.SectionName))
            .Validate(options => options.IntervalSeconds >= AccessCleanupOptions.MinimumIntervalSeconds,
                $"AccessCleanup:IntervalSeconds must be at least {AccessCleanupOptions.MinimumIntervalSeconds}.")
            .Validate(options => options.BatchSize is >= 1 and <= AccessCleanupOptions.MaximumBatchSize,
                $"AccessCleanup:BatchSize must be between 1 and {AccessCleanupOptions.MaximumBatchSize}.")
            .Validate(options => options.MembershipRetentionMonths is >= AccessCleanup.MinimumMembershipRetentionMonths and <= AccessCleanup.MaximumMembershipRetentionMonths,
                $"AccessCleanup:MembershipRetentionMonths must be between {AccessCleanup.MinimumMembershipRetentionMonths} and {AccessCleanup.MaximumMembershipRetentionMonths}.")
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IAccessCleanupOperation, SqlAccessCleanupOperation>();
        services.AddHostedService<AccessCleanupService>();
        return services;
    }
}

public sealed class AccessCleanupService(IServiceScopeFactory scopes, TimeProvider time,
    IOptions<AccessCleanupOptions> options, ILogger<AccessCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(settings.IntervalSeconds), time);
        try
        {
            do
            {
                try
                {
                    var removed = await RunIterationAsync(settings.BatchSize, stoppingToken);
                    if (removed > 0)
                    {
                        logger.LogInformation("Access cleanup removed {Count} expired rows.", removed);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning("Access cleanup failed with {ExceptionType}.", exception.GetType().Name);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    // Drains the backlog one bounded batch at a time; every batch gets a fresh scope and database context.
    private async Task<int> RunIterationAsync(int batchSize, CancellationToken cancellationToken)
    {
        var total = 0;
        int removed;
        do
        {
            await using var scope = scopes.CreateAsyncScope();
            removed = await scope.ServiceProvider.GetRequiredService<IAccessCleanupOperation>()
                .RunAsync(time.GetUtcNow(), batchSize, cancellationToken);
            total += removed;
        }
        while (removed > 0);

        return total;
    }
}

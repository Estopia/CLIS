using System.Collections.Concurrent;
using Clis.Application.Access;
using Clis.Infrastructure.Access;
using Clis.Infrastructure.Persistence;
using Clis.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Clis.Integration.Tests;

public sealed class WorkerLifecycleTests
{
    [Fact]
    public async Task Worker_reports_ready_once_waits_and_stops_cleanly_when_cancelled()
    {
        var logger = new LifecycleLogger();
        using var worker = new WorkerService(logger);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await worker.StartAsync(timeout.Token);
        await logger.Ready.Task.WaitAsync(timeout.Token);

        Assert.NotNull(worker.ExecuteTask);
        Assert.False(worker.ExecuteTask.IsCompleted);
        await worker.StopAsync(timeout.Token);

        Assert.True(worker.ExecuteTask.IsCompletedSuccessfully);
        Assert.Equal(["CLIS Worker ready.", "CLIS Worker stopped."], logger.Messages.ToArray());
    }

    [Fact]
    public async Task Default_worker_registers_no_cleanup_and_starts_and_stops_cleanly()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Services.AddAccessCleanup(builder.Configuration);
        builder.Services.AddHostedService<WorkerService>();
        using var host = builder.Build();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        Assert.DoesNotContain(builder.Services, descriptor => descriptor.ImplementationType == typeof(AccessCleanupService));
        Assert.Single(host.Services.GetServices<IHostedService>());
        await host.StartAsync(timeout.Token);
        await host.StopAsync(timeout.Token);
    }

    [Fact]
    public async Task The_real_worker_composition_runs_cleanup_without_a_key_wrapper_when_persistence_and_the_access_store_are_enabled()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Persistence:Enabled"] = "true",
            ["ConnectionStrings:Clis"] = "Server=design-time.invalid;Database=design-time;Authentication=Active Directory Default;Encrypt=True",
            ["AccessStore:Enabled"] = "true"
        });
        WorkerHost.Configure(builder);
        var operation = new SignallingOperation();
        builder.Services.AddScoped<IAccessCleanupOperation>(_ => operation);
        using var host = builder.Build();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await host.StartAsync(timeout.Token);
        await operation.Called.Task.WaitAsync(timeout.Token);
        await host.StopAsync(timeout.Token);

        Assert.Single(host.Services.GetServices<IHostedService>().OfType<AccessCleanupService>());
        Assert.Null(host.Services.GetService<IKeyWrapper>());
        using var scope = host.Services.CreateScope();
        Assert.Null(scope.ServiceProvider.GetService<ISecretProtector>());
        Assert.IsType<UnavailableAccessSessionStore>(scope.ServiceProvider.GetRequiredService<IAccessSessionStore>());
        Assert.NotNull(scope.ServiceProvider.GetService<ClisDbContext>());
    }

    private sealed class SignallingOperation : IAccessCleanupOperation
    {
        public TaskCompletionSource Called { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<int> RunAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        {
            Called.TrySetResult();
            return Task.FromResult(0);
        }
    }

    private sealed class LifecycleLogger : ILogger<WorkerService>
    {
        public ConcurrentQueue<string> Messages { get; } = new();
        public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            Messages.Enqueue(message);
            if (message == "CLIS Worker ready.")
            {
                Ready.TrySetResult();
            }
        }
    }
}

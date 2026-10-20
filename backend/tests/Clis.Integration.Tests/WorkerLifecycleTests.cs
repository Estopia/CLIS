using System.Collections.Concurrent;
using Clis.Worker;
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

using System.Collections.Concurrent;
using Clis.Worker;
using Clis.Worker.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Clis.Integration.Tests;

public sealed class AccessCleanupServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_failing_iteration_logs_only_the_exception_type_and_the_next_interval_runs_again()
    {
        var operation = new ScriptedOperation(
            (_, _) => throw new InvalidOperationException("synthetic-secret-detail"),
            (_, _) => Task.FromResult(3),
            (_, _) => Task.FromResult(0));
        var (service, timer, logger) = Create(operation, intervalSeconds: 60, batchSize: 123);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await service.StartAsync(timeout.Token);
        await operation.WaitForCallsAsync(1, timeout.Token);
        await logger.WaitForAsync("Access cleanup failed", timeout.Token);
        Assert.False(service.ExecuteTask!.IsCompleted);

        timer.Tick();
        await operation.WaitForCallsAsync(3, timeout.Token);
        await service.StopAsync(timeout.Token);

        Assert.Equal(TimeSpan.FromSeconds(60), timer.Period);
        Assert.All(operation.Batches, batch => Assert.Equal(123, batch));
        Assert.All(operation.Nows, now => Assert.Equal(Start, now));
        var failure = Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Equal("Access cleanup failed with InvalidOperationException.", failure.Message);
        Assert.Null(failure.Exception);
        Assert.DoesNotContain(logger.Entries, entry => entry.Message.Contains("synthetic-secret-detail"));
        Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task An_operation_cancellation_that_is_not_a_shutdown_is_logged_and_the_next_interval_runs_again()
    {
        var operation = new ScriptedOperation(
            (_, _) => throw new OperationCanceledException(),
            (_, _) => Task.FromResult(1),
            (_, _) => Task.FromResult(0));
        var (service, timer, logger) = Create(operation);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await service.StartAsync(timeout.Token);
        await operation.WaitForCallsAsync(1, timeout.Token);
        await logger.WaitForAsync("Access cleanup failed", timeout.Token);
        Assert.False(service.ExecuteTask!.IsCompleted, "The service must keep running when stoppingToken was not cancelled.");

        timer.Tick();
        await operation.WaitForCallsAsync(3, timeout.Token);
        await service.StopAsync(timeout.Token);

        Assert.Contains(logger.Entries, entry => entry.Message == "Access cleanup failed with OperationCanceledException.");
        Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task An_iteration_repeats_until_a_batch_removes_nothing_and_logs_only_the_count()
    {
        var operation = new ScriptedOperation((_, _) => Task.FromResult(500), (_, _) => Task.FromResult(2), (_, _) => Task.FromResult(0));
        var (service, _, logger) = Create(operation);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await service.StartAsync(timeout.Token);
        await operation.WaitForCallsAsync(3, timeout.Token);
        await logger.WaitForAsync("removed 502", timeout.Token);
        await service.StopAsync(timeout.Token);

        Assert.Equal(3, operation.Calls);
        Assert.Contains(logger.Entries, entry => entry.Message == "Access cleanup removed 502 expired rows.");
    }

    [Fact]
    public async Task Cancellation_interrupts_a_running_iteration_promptly_without_a_failure_log()
    {
        var operation = new ScriptedOperation(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return 0;
        });
        var (service, _, logger) = Create(operation);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await service.StartAsync(timeout.Token);
        await operation.WaitForCallsAsync(1, timeout.Token);
        await service.StopAsync(timeout.Token);

        Assert.True(service.ExecuteTask!.IsCompletedSuccessfully);
        Assert.DoesNotContain(logger.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Cancellation_while_waiting_for_the_next_interval_stops_the_service()
    {
        var operation = new ScriptedOperation((_, _) => Task.FromResult(0));
        var (service, _, _) = Create(operation);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await service.StartAsync(timeout.Token);
        await operation.WaitForCallsAsync(1, timeout.Token);
        await service.StopAsync(timeout.Token);

        Assert.True(service.ExecuteTask!.IsCompletedSuccessfully);
        Assert.Equal(1, operation.Calls);
    }

    [Theory]
    [InlineData("true", "false")]
    [InlineData("false", "true")]
    [InlineData("false", "false")]
    public void Cleanup_is_unregistered_unless_persistence_and_the_access_store_are_both_enabled(string persistence, string accessStore)
    {
        var services = Register(new Dictionary<string, string?>
        {
            ["Persistence:Enabled"] = persistence,
            ["AccessStore:Enabled"] = accessStore
        });

        AssertNotRegistered(services);
    }

    [Fact]
    public void Cleanup_is_registered_with_documented_defaults_when_persistence_and_the_access_store_are_enabled()
    {
        var services = Register(Enabled());

        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IHostedService)
            && descriptor.ImplementationType == typeof(AccessCleanupService));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IAccessCleanupOperation));
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AccessCleanupOptions>>().Value;
        Assert.Equal(60, options.IntervalSeconds);
        Assert.Equal(500, options.BatchSize);
        Assert.Equal(24, options.MembershipRetentionMonths);
    }

    [Theory]
    [InlineData("12")]
    [InlineData("24")]
    [InlineData("36")]
    public void Membership_retention_boundaries_are_accepted(string months)
    {
        using var provider = Register(Enabled(retention: months)).BuildServiceProvider();

        Assert.Equal(int.Parse(months), provider.GetRequiredService<IOptions<AccessCleanupOptions>>().Value.MembershipRetentionMonths);
    }

    [Theory]
    [InlineData("11")]
    [InlineData("37")]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task Membership_retention_outside_twelve_to_thirty_six_months_fails_host_startup(string months)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(Enabled(retention: months));
        builder.Services.AddAccessCleanup(builder.Configuration);
        using var host = builder.Build();

        var failure = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());
        Assert.Contains("MembershipRetentionMonths", failure.Message);
    }

    [Theory]
    [InlineData("5", "1")]
    [InlineData("3600", "5000")]
    public void Boundary_options_are_accepted(string interval, string batch)
    {
        using var provider = Register(Enabled(interval, batch)).BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<AccessCleanupOptions>>().Value;
        Assert.Equal(int.Parse(interval), options.IntervalSeconds);
        Assert.Equal(int.Parse(batch), options.BatchSize);
    }

    [Theory]
    [InlineData("4", "500")]
    [InlineData("0", "500")]
    [InlineData("-1", "500")]
    [InlineData("60", "0")]
    [InlineData("60", "-1")]
    [InlineData("60", "5001")]
    public async Task Invalid_options_fail_host_startup(string interval, string batch)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(Enabled(interval, batch));
        builder.Services.AddAccessCleanup(builder.Configuration);
        using var host = builder.Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());
    }

    [Fact]
    public async Task Invalid_options_are_ignored_while_cleanup_is_disabled()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["AccessCleanup:BatchSize"] = "0" });
        builder.Services.AddAccessCleanup(builder.Configuration);
        using var host = builder.Build();

        await host.StartAsync();
        await host.StopAsync();
    }

    private static Dictionary<string, string?> Enabled(string interval = "60", string batch = "500", string retention = "24") => new()
    {
        ["Persistence:Enabled"] = "true",
        ["AccessStore:Enabled"] = "true",
        ["AccessCleanup:IntervalSeconds"] = interval,
        ["AccessCleanup:BatchSize"] = batch,
        ["AccessCleanup:MembershipRetentionMonths"] = retention
    };

    private static IServiceCollection Register(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddAccessCleanup(configuration);
    }

    private static void AssertNotRegistered(IServiceCollection services)
    {
        Assert.DoesNotContain(services, descriptor => descriptor.ImplementationType == typeof(AccessCleanupService));
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(IAccessCleanupOperation));
    }

    private static (AccessCleanupService Service, ManualTimerProvider Timer, CapturingLogger Logger) Create(
        ScriptedOperation operation, int intervalSeconds = 60, int batchSize = 500)
    {
        var provider = new ServiceCollection().AddSingleton<IAccessCleanupOperation>(operation).BuildServiceProvider();
        var timer = new ManualTimerProvider(Start);
        var logger = new CapturingLogger();
        var service = new AccessCleanupService(provider.GetRequiredService<IServiceScopeFactory>(), timer,
            Options.Create(new AccessCleanupOptions { IntervalSeconds = intervalSeconds, BatchSize = batchSize }), logger);
        return (service, timer, logger);
    }

    private sealed class ScriptedOperation(params Func<int, CancellationToken, Task<int>>[] script) : IAccessCleanupOperation
    {
        private int calls;
        public int Calls => Volatile.Read(ref calls);
        public ConcurrentQueue<int> Batches { get; } = new();
        public ConcurrentQueue<DateTimeOffset> Nows { get; } = new();

        public Task<int> RunAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        {
            var index = Interlocked.Increment(ref calls) - 1;
            Batches.Enqueue(batchSize);
            Nows.Enqueue(now);
            return index < script.Length ? script[index](batchSize, cancellationToken) : Task.FromResult(0);
        }

        public async Task WaitForCallsAsync(int count, CancellationToken cancellationToken)
        {
            while (Calls < count)
            {
                await Task.Delay(10, cancellationToken);
            }
        }
    }

    private sealed class ManualTimerProvider(DateTimeOffset now) : TimeProvider
    {
        private ManualTimer? timer;
        public TimeSpan Period => timer?.Period ?? TimeSpan.Zero;
        public override DateTimeOffset GetUtcNow() => now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            timer = new ManualTimer(callback, state, period);

        public void Tick() => timer!.Fire();
    }

    private sealed class ManualTimer(TimerCallback callback, object? state, TimeSpan period) : ITimer
    {
        public TimeSpan Period { get; private set; } = period;
        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Period = period;
            return true;
        }

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

    private sealed class CapturingLogger : ILogger<AccessCleanupService>
    {
        public ConcurrentQueue<LogEntry> Entries { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Enqueue(new LogEntry(logLevel, formatter(state, exception), exception));

        public async Task WaitForAsync(string fragment, CancellationToken cancellationToken)
        {
            while (!Entries.Any(entry => entry.Message.Contains(fragment)))
            {
                await Task.Delay(10, cancellationToken);
            }
        }
    }
}

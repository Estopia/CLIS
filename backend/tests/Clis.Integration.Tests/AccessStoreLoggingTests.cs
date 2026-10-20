using System.Collections.Concurrent;
using Clis.Application.Access;
using Clis.Infrastructure.Access;
using Clis.Infrastructure.Persistence;
using Clis.Infrastructure.Persistence.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Clis.Integration.Tests;

public sealed class AccessStoreLoggingTests
{
    [Theory]
    [InlineData("Clis.Api")]
    [InlineData("Clis.Worker")]
    public void Entity_Framework_failures_are_not_logged_by_either_host_configuration(string project)
    {
        using var logs = new CapturedLogs();
        using var factory = HostLogging.CreateFactory(project, logs);

        foreach (var category in new[]
        {
            "Microsoft.EntityFrameworkCore.Update",
            "Microsoft.EntityFrameworkCore.Database.Command",
            "Microsoft.EntityFrameworkCore.Query"
        })
        {
            Assert.False(factory.CreateLogger(category).IsEnabled(LogLevel.Error), $"{project} still logs {category} errors, whose messages can carry digests.");
        }
    }

    [Fact]
    public async Task A_key_service_outage_leaves_one_store_side_line_with_the_exception_type_only()
    {
        var logs = new CapturedLogs();
        var options = new DbContextOptionsBuilder<ClisDbContext>()
            .UseSqlServer("Server=design-time.invalid;Database=design-time;Authentication=Active Directory Default;Encrypt=True").Options;
        await using var context = new ClisDbContext(options);
        var store = new SqlAccessSessionStore(context, new EnvelopeSecretProtector(new FailingKeyWrapper()), TimeProvider.System,
            new CapturingLogger<SqlAccessSessionStore>(logs));

        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() =>
            store.CreateTransactionAsync(new NewSignInTransaction(new string('a', 64), "state-value", "nonce-value", "verifier-value"), default));

        var line = Assert.Single(logs.Lines);
        Assert.Equal("Access store operation create failed with AccessStoreUnavailableException.", line);
    }

    private sealed class FailingKeyWrapper : IKeyWrapper
    {
        public Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken) => throw new InvalidOperationException("synthetic");
        public Task<byte[]> UnwrapAsync(WrappedKey key, CancellationToken cancellationToken) => throw new InvalidOperationException("synthetic");
    }
}

/// <summary>Collects every formatted message plus the full exception text, like a console logger would print it.</summary>
internal sealed class CapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<string> lines = new();
    public IReadOnlyCollection<string> Lines => lines;
    public string Text => string.Join('\n', lines);
    public void Add(string line) => lines.Enqueue(line);
    public ILogger CreateLogger(string categoryName) => new CapturingLogger<object>(this);
    public void Dispose()
    {
    }
}

internal sealed class CapturingLogger<T>(CapturedLogs logs) : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        logs.Add(formatter(state, exception) + exception);
}

internal static class HostLogging
{
    /// <summary>Applies a host's real <c>Logging</c> configuration to the given provider.</summary>
    public static ILoggerFactory CreateFactory(string project, ILoggerProvider provider)
    {
        var configuration = new ConfigurationBuilder().AddJsonFile(SettingsPath(project)).Build();
        return LoggerFactory.Create(builder => builder.AddConfiguration(configuration.GetSection("Logging")).AddProvider(provider));
    }

    private static string SettingsPath(string project)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "backend", "src", project, "appsettings.json");
            if (File.Exists(candidate)) return candidate;
        }

        throw new FileNotFoundException($"appsettings.json of {project} was not found above the test output.");
    }
}

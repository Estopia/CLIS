using Clis.Application.Access;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Clis.Integration.Tests;

internal sealed class AccessStoreHost : IAsyncDisposable
{
    public SyntheticIdentity Identity { get; } = new();
    public RecordingAccessSessionStore Store { get; } = new();
    public WebApplicationFactory<Program> Factory { get; }

    public AccessStoreHost(bool enabled = true, int permitLimit = 600, bool useDefaultStore = false, int readPermitLimit = 1200,
        ILoggerProvider? logs = null) =>
        Factory = new BootstrapFactory("Production").WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            Identity.Configure(services, enabled, permitLimit, readPermitLimit);
            if (logs is not null)
            {
                services.AddLogging(logging => logging.ClearProviders().AddProvider(logs).AddFilter((category, level) => true));
            }
            if (useDefaultStore) return;
            services.RemoveAll<IAccessSessionStore>();
            services.AddSingleton<IAccessSessionStore>(Store);
        }));

    public HttpClient Client(string? token = null, bool https = true)
    {
        var client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(https ? "https://localhost" : "http://localhost")
        });
        if (token is not null) client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        Identity.Dispose();
    }
}

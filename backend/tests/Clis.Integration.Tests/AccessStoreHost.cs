using Clis.Application.Access;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Clis.Integration.Tests;

internal sealed class AccessStoreHost : IAsyncDisposable
{
    public SyntheticIdentity Identity { get; } = new();
    public RecordingAccessSessionStore Store { get; } = new();
    public WebApplicationFactory<Program> Factory { get; }

    public AccessStoreHost(bool enabled = true, int permitLimit = 600, bool useDefaultStore = false) =>
        Factory = new BootstrapFactory("Production").WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            Identity.Configure(services, enabled, permitLimit);
            if (useDefaultStore) return;
            services.RemoveAll<IAccessSessionStore>();
            services.AddSingleton<IAccessSessionStore>(Store);
        }));

    public HttpClient Client(string? token = null)
    {
        var client = Factory.CreateClient();
        if (token is not null) client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        Identity.Dispose();
    }
}

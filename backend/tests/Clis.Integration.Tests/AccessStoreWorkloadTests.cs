using System.Net;
using System.Net.Http.Headers;
using Clis.Api.Configuration;
using Clis.Api.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Clis.Integration.Tests;

public sealed class AccessStoreWorkloadTests : IDisposable
{
    private readonly SyntheticIdentity identity = new();

    [Fact]
    public async Task A_workload_token_is_accepted_by_the_workload_policy_only()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(Get("/test-workload", identity.WorkloadToken()))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Get("/test-user", identity.WorkloadToken()))).StatusCode);
    }

    [Fact]
    public async Task User_tokens_cannot_use_the_workload_policy()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Get("/test-workload", identity.UserToken()))).StatusCode);
    }

    [Theory]
    [InlineData("missing-role")]
    [InlineData("wrong-role")]
    [InlineData("delegated-scope")]
    [InlineData("unapproved-caller")]
    [InlineData("duplicate-caller")]
    [InlineData("missing-caller")]
    [InlineData("tenant")]
    [InlineData("version")]
    public async Task Workload_tokens_must_carry_the_role_an_approved_caller_and_no_delegated_scope(string fault)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var token = identity.WorkloadToken(claims =>
        {
            switch (fault)
            {
                case "missing-role": claims.Remove("roles"); break;
                case "wrong-role": claims["roles"] = new[] { "Administrator" }; break;
                case "delegated-scope": claims["scp"] = AccessControlRegistration.DelegatedScope; break;
                case "unapproved-caller": claims["azp"] = Guid.NewGuid().ToString(); break;
                case "duplicate-caller": claims["azp"] = new[] { identity.WorkloadClient.ToString(), Guid.NewGuid().ToString() }; break;
                case "missing-caller": claims.Remove("azp"); break;
                case "tenant": claims["tid"] = Guid.NewGuid().ToString(); break;
                case "version": claims["ver"] = "1.0"; break;
            }
        });

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Get("/test-workload", token))).StatusCode);
    }

    [Fact]
    public async Task The_disabled_default_rejects_even_a_correctly_signed_workload_token()
    {
        await using var factory = CreateFactory(accessStoreEnabled: false);
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Get("/test-workload", identity.WorkloadToken()))).StatusCode);
    }

    [Theory]
    [InlineData("overlap")]
    [InlineData("empty")]
    [InlineData("malformed")]
    [InlineData("authentication-off")]
    public async Task Enabled_access_store_requires_valid_disjoint_workload_ids_and_enabled_authentication(string fault)
    {
        await using var factory = CreateFactory().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.PostConfigure<AccessStoreOptions>(options =>
            {
                switch (fault)
                {
                    case "overlap": options.WorkloadClientIds = [identity.UserClient.ToString()]; break;
                    case "empty": options.WorkloadClientIds = []; break;
                    case "malformed": options.WorkloadClientIds = ["invalid"]; break;
                }
            })).ConfigureTestServices(services =>
            {
                if (fault == "authentication-off") services.PostConfigure<AzureAdOptions>(options => options.Enabled = false);
            }));

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    public void Dispose() => identity.Dispose();

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> CreateFactory(bool accessStoreEnabled = true) =>
        new BootstrapFactory("Production").WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStartupFilter, WorkloadProbeEndpoints>();
            identity.Configure(services, accessStoreEnabled);
        }));

    private static HttpRequestMessage Get(string path, string token) => new(HttpMethod.Get, path)
    {
        Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) }
    };
}

internal sealed class WorkloadProbeEndpoints : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.UseRouting();
        next(app);
        app.UseEndpoints(endpoints =>
        {
            endpoints.MapGet("/test-workload", () => Results.NoContent()).RequireAuthorization(AccessStoreRegistration.Policy);
            endpoints.MapGet("/test-user", () => Results.NoContent());
        });
    };
}

using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Clis.Api.Configuration;
using Clis.Api.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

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

    [Theory]
    [InlineData("id-token")]
    [InlineData("wrong-audience")]
    [InlineData("wrong-issuer")]
    [InlineData("expired")]
    [InlineData("bad-signature")]
    [InlineData("alg-none")]
    [InlineData("alg-rs512")]
    [InlineData("alg-hs256")]
    public async Task Workload_tokens_failing_token_level_checks_are_rejected(string fault)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var otherKey = RSA.Create(2048);
        var token = identity.WorkloadToken(
            mutate: claims =>
            {
                if (fault == "id-token")
                {
                    claims.Remove("roles");
                    claims["nonce"] = "synthetic-nonce";
                }
            },
            lifetime: fault == "expired" ? TimeSpan.FromSeconds(-60) : null,
            shape: descriptor =>
            {
                switch (fault)
                {
                    case "id-token": descriptor.Audience = identity.WorkloadClient.ToString(); break;
                    case "wrong-audience": descriptor.Audience = Guid.NewGuid().ToString(); break;
                    case "wrong-issuer": descriptor.Issuer = $"https://login.microsoftonline.com/{Guid.NewGuid()}/v2.0"; break;
                    case "bad-signature":
                        descriptor.SigningCredentials = new SigningCredentials(
                            new RsaSecurityKey(otherKey) { KeyId = "synthetic-test" }, SecurityAlgorithms.RsaSha256);
                        break;
                    case "alg-none": descriptor.SigningCredentials = null; break;
                    case "alg-rs512": descriptor.SigningCredentials = identity.Credentials(SecurityAlgorithms.RsaSha512); break;
                    case "alg-hs256":
                        descriptor.SigningCredentials = new SigningCredentials(
                            new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) { KeyId = "synthetic-test" },
                            SecurityAlgorithms.HmacSha256);
                        break;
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

    [Fact]
    public async Task The_disabled_workload_scheme_makes_no_network_request()
    {
        var recorder = new RecordingNetworkHandler();
        await using var factory = CreateRecordingFactory(accessStoreEnabled: false, recorder);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Get("/test-workload", identity.WorkloadToken()))).StatusCode);
        Assert.Equal(0, recorder.Requests);
    }

    [Fact]
    public async Task The_enabled_workload_scheme_reaches_the_recording_backchannel()
    {
        var recorder = new RecordingNetworkHandler();
        await using var factory = CreateRecordingFactory(accessStoreEnabled: true, recorder);
        using var client = factory.CreateClient();

        try
        {
            await client.SendAsync(Get("/test-workload", identity.WorkloadToken()));
        }
        catch (Exception)
        {
            // The recording handler refuses the metadata request; only the attempt matters for this control.
        }

        Assert.True(recorder.Requests > 0);
    }

    [Theory]
    [InlineData("overlap")]
    [InlineData("overlap-uppercase")]
    [InlineData("overlap-without-hyphens")]
    [InlineData("overlap-braced")]
    [InlineData("empty")]
    [InlineData("malformed")]
    [InlineData("empty-guid")]
    [InlineData("permit-zero")]
    [InlineData("permit-negative")]
    [InlineData("read-permit-zero")]
    [InlineData("read-permit-negative")]
    [InlineData("overlap-api-client")]
    [InlineData("overlap-api-client-uppercase")]
    [InlineData("overlap-api-client-without-hyphens")]
    [InlineData("authentication-off")]
    public async Task Enabled_access_store_requires_valid_disjoint_workload_ids_a_positive_permit_and_enabled_authentication(string fault)
    {
        await using var factory = CreateFactory().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.PostConfigure<AccessStoreOptions>(options =>
            {
                switch (fault)
                {
                    case "overlap": options.WorkloadClientIds = [identity.UserClient.ToString()]; break;
                    case "overlap-uppercase": options.WorkloadClientIds = [identity.UserClient.ToString().ToUpperInvariant()]; break;
                    case "overlap-without-hyphens": options.WorkloadClientIds = [identity.UserClient.ToString("N")]; break;
                    case "overlap-braced": options.WorkloadClientIds = [identity.UserClient.ToString("B")]; break;
                    case "empty": options.WorkloadClientIds = []; break;
                    case "malformed": options.WorkloadClientIds = ["invalid"]; break;
                    case "empty-guid": options.WorkloadClientIds = [Guid.Empty.ToString()]; break;
                    case "permit-zero": options.PermitLimitPerMinute = 0; break;
                    case "permit-negative": options.PermitLimitPerMinute = -1; break;
                    case "read-permit-zero": options.ReadPermitLimitPerMinute = 0; break;
                    case "read-permit-negative": options.ReadPermitLimitPerMinute = -1; break;
                    case "overlap-api-client": options.WorkloadClientIds = [identity.Api.ToString()]; break;
                    case "overlap-api-client-uppercase": options.WorkloadClientIds = [identity.Api.ToString().ToUpperInvariant()]; break;
                    case "overlap-api-client-without-hyphens": options.WorkloadClientIds = [identity.Api.ToString("N")]; break;
                }
            })).ConfigureTestServices(services =>
            {
                if (fault == "authentication-off") services.PostConfigure<AzureAdOptions>(options => options.Enabled = false);
            }));

        StartupRejection.Expect<OptionsValidationException>(factory);
    }

    public void Dispose() => identity.Dispose();

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> CreateRecordingFactory(
        bool accessStoreEnabled, RecordingNetworkHandler recorder) =>
        new BootstrapFactory("Production").WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStartupFilter, WorkloadProbeEndpoints>();
            identity.ConfigureAzureAd(services);
            services.PostConfigure<AccessStoreOptions>(options =>
            {
                options.Enabled = accessStoreEnabled;
                options.WorkloadClientIds = [identity.WorkloadClient.ToString()];
            });
            identity.ConfigureJwt(services, JwtBearerDefaults.AuthenticationScheme);
            services.Configure<JwtBearerOptions>(AccessStoreRegistration.WorkloadScheme, options => options.BackchannelHttpHandler = recorder);
        }));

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

internal sealed class RecordingNetworkHandler : HttpMessageHandler
{
    private int requests;
    public int Requests => Volatile.Read(ref requests);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref requests);
        throw new HttpRequestException("Synthetic tests must not perform network requests.");
    }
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

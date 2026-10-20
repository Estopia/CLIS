using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Clis.Api.Configuration;
using Clis.Api.Security;
using Clis.Application.Access;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Clis.Integration.Tests;

public sealed class AccessControlTests : IDisposable
{
    private readonly Guid tenant = Guid.NewGuid();
    private readonly Guid audience = Guid.NewGuid();
    private readonly Guid callingClient = Guid.NewGuid();
    private readonly Guid subject = Guid.NewGuid();
    private readonly Guid organisation = Guid.NewGuid();
    private readonly Guid laboratory = Guid.NewGuid();
    private readonly RSA signingKey = RSA.Create(2048);
    private bool membershipEnabled = true;
    private Guid? activeLaboratory;
    private string Issuer => $"https://login.microsoftonline.com/{tenant}/v2.0";
    private string Resource => $"/test-access/{organisation}/{laboratory}";

    [Fact]
    public async Task New_endpoints_require_authentication_by_default()
    {
        await using var factory = new BootstrapFactory("Production").WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, AccessProbeEndpoints>()));
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/test-access/default");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
    }

    [Fact]
    public async Task Disabled_authentication_never_accepts_even_a_signed_token()
    {
        await using var factory = CreateFactory(enabled: false);
        using var client = factory.CreateClient();
        using var request = Request(Resource, Token());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Valid_token_and_current_server_membership_allow_access()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var request = Request(Resource, Token());
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(request)).StatusCode);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.NoContent)]
    [InlineData("missing-scope", HttpStatusCode.Forbidden)]
    [InlineData("wrong-scope", HttpStatusCode.Forbidden)]
    public async Task Default_policy_requires_exact_delegated_scope(string? fault, HttpStatusCode expected)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var request = Request("/test-access/default", Token(fault));
        Assert.Equal(expected, (await client.SendAsync(request)).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failure_logs_do_not_contain_tokens_or_sensitive_exception_messages(bool membershipFailure)
    {
        var logs = new CapturingLoggerProvider();
        await using var factory = CreateFactory().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddLogging(logging => logging.ClearProviders().AddProvider(logs)
                .AddFilter((category, level) => true).AddFilter("Microsoft.AspNetCore", LogLevel.Trace));
            if (membershipFailure)
            {
                services.RemoveAll<IMembershipPermissionStore>();
                services.AddSingleton<IMembershipPermissionStore, FailingMembershipStore>();
            }
        }));
        using var client = factory.CreateClient();
        var token = Token(membershipFailure ? null : "signature");
        using var request = Request(Resource, token);
        var response = await client.SendAsync(request);
        Assert.Equal(membershipFailure ? HttpStatusCode.InternalServerError : HttpStatusCode.Unauthorized, response.StatusCode);
        var messages = string.Join('\n', logs.Messages);
        Assert.NotEmpty(messages);
        Assert.Contains(membershipFailure ? "Clis.Api.Errors.GlobalExceptionHandler" :
            "Microsoft.AspNetCore.Authentication.JwtBearer", messages);
        Assert.DoesNotContain(token, messages);
        Assert.DoesNotContain("synthetic-sensitive-membership-payload", messages);
        Assert.DoesNotContain("synthetic-sensitive-membership-payload", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("audience-slash")]
    [InlineData("signature")]
    [InlineData("unsigned")]
    [InlineData("expired")]
    [InlineData("future")]
    [InlineData("no-expiry")]
    [InlineData("tenant")]
    [InlineData("missing-tenant")]
    [InlineData("duplicate-tenant")]
    [InlineData("subject")]
    [InlineData("missing-subject")]
    [InlineData("duplicate-subject")]
    [InlineData("version")]
    [InlineData("unapproved-caller")]
    [InlineData("missing-caller")]
    [InlineData("malformed-caller")]
    [InlineData("empty-caller")]
    [InlineData("duplicate-caller")]
    [InlineData("legacy-caller")]
    [InlineData("malformed")]
    public async Task Invalid_tokens_return_safe_401_without_external_calls(string fault)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var token = Token(fault);
        using var request = Request(Resource, token);
        request.Headers.Add("X-Correlation-ID", "access-test");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Null(Assert.Single(response.Headers.WwwAuthenticate).Parameter);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(401, problem.GetProperty("status").GetInt32());
        Assert.Equal("access-test", problem.GetProperty("correlationId").GetString());
        Assert.False(problem.TryGetProperty("detail", out _));
        Assert.DoesNotContain(token, problem.ToString());
    }

    [Theory]
    [InlineData("missing-scope")]
    [InlineData("wrong-scope")]
    [InlineData("scope-substring")]
    [InlineData("machine")]
    [InlineData("unregistered-subject")]
    public async Task Id_tokens_wrong_scopes_and_machine_roles_cannot_grant_user_access(string fault)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var request = Request(Resource, Token(fault));
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(403, problem.GetProperty("status").GetInt32());
        Assert.False(problem.TryGetProperty("detail", out _));
    }

    [Theory]
    [InlineData("organisation")]
    [InlineData("laboratory")]
    [InlineData("zero")]
    [InlineData("malformed")]
    public async Task Route_selection_and_forged_headers_do_not_grant_membership(string boundary)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var requestedOrganisation = boundary == "organisation" ? Guid.NewGuid() : organisation;
        var requestedLaboratory = boundary switch
        {
            "laboratory" => Guid.NewGuid().ToString(),
            "zero" => Guid.Empty.ToString(),
            "malformed" => "invalid",
            _ => laboratory.ToString()
        };
        using var request = Request($"/test-access/{requestedOrganisation}/{requestedLaboratory}", Token());
        request.Headers.Add("X-Organisation-ID", organisation.ToString());
        request.Headers.Add("X-Laboratory-ID", laboratory.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Default_membership_provider_denies_all_access()
    {
        await using var factory = CreateFactory(useTestMembership: false);
        using var client = factory.CreateClient();
        using var request = Request(Resource, Token());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task A_membership_store_outage_denies_access_without_a_server_error()
    {
        await using var factory = CreateFactory().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMembershipPermissionStore>();
            services.AddSingleton<IMembershipPermissionStore, UnavailableStore>();
        }));
        using var client = factory.CreateClient();
        using var request = Request(Resource, Token());

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(problem.TryGetProperty("detail", out _));
    }

    [Fact]
    public async Task Membership_revocation_is_observed_without_waiting_for_token_expiry()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var token = Token();
        using var first = Request(Resource, token);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(first)).StatusCode);
        membershipEnabled = false;
        using var second = Request(Resource, token);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(second)).StatusCode);
    }

    [Fact]
    public async Task Laboratory_change_invalidates_stale_selection_with_the_same_token()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var token = Token();
        using var first = Request(Resource, token);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(first)).StatusCode);
        activeLaboratory = Guid.NewGuid();
        using var stale = Request(Resource, token);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(stale)).StatusCode);
        using var current = Request($"/test-access/{organisation}/{activeLaboratory}", token);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(current)).StatusCode);
    }

    [Fact]
    public async Task Enabled_authentication_requires_explicit_valid_configuration()
    {
        await using var factory = new BootstrapFactory("Production").WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.PostConfigure<AzureAdOptions>(options => options.Enabled = true)));
        StartupRejection.Expect<Microsoft.Extensions.Options.OptionsValidationException>(factory);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("malformed")]
    [InlineData("empty-guid")]
    [InlineData("partly-invalid")]
    public async Task Enabled_authentication_requires_an_explicit_valid_caller_allow_list(string fault)
    {
        await using var factory = CreateFactory().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.PostConfigure<AzureAdOptions>(options => options.AllowedClientIds = fault switch
            {
                "missing" => [],
                "empty-guid" => [Guid.Empty.ToString()],
                "partly-invalid" => [callingClient.ToString(), "invalid"],
                _ => ["invalid"]
            })));
        StartupRejection.Expect<Microsoft.Extensions.Options.OptionsValidationException>(factory);
    }

    public void Dispose() => signingKey.Dispose();

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> CreateFactory(
        bool enabled = true, bool useTestMembership = true) =>
        new BootstrapFactory("Production").WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStartupFilter, AccessProbeEndpoints>();
            services.PostConfigure<AzureAdOptions>(options =>
            {
                options.Enabled = enabled;
                options.TenantId = tenant.ToString();
                options.ClientId = audience.ToString();
                options.Audience = audience.ToString();
                options.AllowedClientIds = [callingClient.ToString()];
            });
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var metadata = new OpenIdConnectConfiguration { Issuer = Issuer };
                metadata.SigningKeys.Add(new RsaSecurityKey(signingKey.ExportParameters(false)) { KeyId = "synthetic-test" });
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(metadata);
                options.Backchannel = new HttpClient(new RejectNetworkHandler());
            });
            if (useTestMembership)
            {
                services.RemoveAll<IMembershipPermissionStore>();
                services.AddSingleton<IMembershipPermissionStore>(new TestMembershipStore(this));
            }
        }));

    private string Token(string? fault = null)
    {
        if (fault == "malformed") return "not-a-token";
        var claims = new Dictionary<string, object>
        {
            ["tid"] = tenant.ToString(),
            ["oid"] = subject.ToString(),
            ["ver"] = "2.0",
            ["scp"] = $"other.scope {AccessControlRegistration.DelegatedScope}",
            ["azp"] = callingClient.ToString(),
            ["roles"] = new[] { "Administrator" },
            ["organisationId"] = organisation.ToString(),
            ["laboratoryId"] = laboratory.ToString()
        };
        switch (fault)
        {
            case "tenant": claims["tid"] = Guid.NewGuid().ToString(); break;
            case "missing-tenant": claims.Remove("tid"); break;
            case "duplicate-tenant": claims["tid"] = new[] { tenant.ToString(), Guid.NewGuid().ToString() }; break;
            case "subject": claims["oid"] = Guid.Empty.ToString(); break;
            case "unregistered-subject": claims["oid"] = Guid.NewGuid().ToString(); break;
            case "missing-subject": claims.Remove("oid"); break;
            case "duplicate-subject": claims["oid"] = new[] { subject.ToString(), Guid.NewGuid().ToString() }; break;
            case "version": claims["ver"] = "1.0"; break;
            case "unapproved-caller": claims["azp"] = Guid.NewGuid().ToString(); break;
            case "missing-caller": claims.Remove("azp"); break;
            case "malformed-caller": claims["azp"] = "invalid"; break;
            case "empty-caller": claims["azp"] = Guid.Empty.ToString(); break;
            case "duplicate-caller": claims["azp"] = new[] { callingClient.ToString(), Guid.NewGuid().ToString() }; break;
            case "legacy-caller": claims.Remove("azp"); claims["appid"] = callingClient.ToString(); break;
            case "missing-scope":
            case "machine": claims.Remove("scp"); break;
            case "wrong-scope": claims["scp"] = "another.scope"; break;
            case "scope-substring": claims["scp"] = "not.clis.access.more"; break;
        }
        using var otherKey = RSA.Create(2048);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = fault == "issuer" ? "https://issuer.invalid/v2.0" : Issuer,
            Audience = fault switch
            {
                "audience" => Guid.NewGuid().ToString(),
                "audience-slash" => $"{audience}/",
                _ => audience.ToString()
            },
            Claims = claims,
            IssuedAt = DateTime.UtcNow.AddMinutes(-10),
            NotBefore = fault == "future" ? DateTime.UtcNow.AddMinutes(5) : DateTime.UtcNow.AddMinutes(-10),
            Expires = fault == "expired" ? DateTime.UtcNow.AddMinutes(-5) :
                fault == "no-expiry" ? null : DateTime.UtcNow.AddMinutes(10),
            SigningCredentials = fault == "unsigned" ? null : new SigningCredentials(
                new RsaSecurityKey(fault == "signature" ? otherKey : signingKey) { KeyId = "synthetic-test" },
                SecurityAlgorithms.RsaSha256)
        };
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
    }

    private static HttpRequestMessage Request(string resource, string token) => new(HttpMethod.Get, resource)
    {
        Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) }
    };

    private sealed class TestMembershipStore(AccessControlTests fixture) : IMembershipPermissionStore
    {
        public Task<bool> HasPermissionAsync(AccessSubject candidate, LaboratoryScope scope,
            LaboratoryPermission permission, CancellationToken cancellationToken) => Task.FromResult(
                fixture.membershipEnabled && candidate == new AccessSubject(fixture.tenant, fixture.subject) &&
                scope == new LaboratoryScope(fixture.organisation, fixture.activeLaboratory ?? fixture.laboratory) &&
                permission == LaboratoryPermission.Read);
    }

    private sealed class RejectNetworkHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Authentication tests must not perform network requests.");
    }

    private sealed class UnavailableStore : IMembershipPermissionStore
    {
        public Task<bool> HasPermissionAsync(AccessSubject candidate, LaboratoryScope scope,
            LaboratoryPermission permission, CancellationToken cancellationToken) =>
            throw new AccessStoreUnavailableException();
    }

    private sealed class FailingMembershipStore : IMembershipPermissionStore
    {
        public Task<bool> HasPermissionAsync(AccessSubject candidate, LaboratoryScope scope,
            LaboratoryPermission permission, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("synthetic-sensitive-membership-payload");
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Messages { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Messages, categoryName);
        public void Dispose() { }

        private sealed class CapturingLogger(System.Collections.Concurrent.ConcurrentQueue<string> messages, string categoryName) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) => messages.Enqueue($"{categoryName}: {formatter(state, exception)} {exception}");
        }
    }
}

internal sealed class AccessProbeEndpoints : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.UseRouting();
        next(app);
        app.UseEndpoints(endpoints =>
        {
            endpoints.MapGet("/test-access/default", () => Results.NoContent());
            endpoints.MapGet("/test-access/{organisationId}/{laboratoryId}", () => Results.NoContent())
                .RequireAuthorization(LaboratoryPermissionHandler.ReadPolicy);
        });
    };
}

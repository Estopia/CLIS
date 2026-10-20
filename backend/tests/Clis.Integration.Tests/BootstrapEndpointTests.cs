using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Clis.Api.Configuration;
using Clis.Api.Errors;
using Clis.Api.Middleware;
using Clis.Infrastructure.Configuration;
using Clis.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Clis.Integration.Tests;

public sealed class BootstrapEndpointTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Public_bootstrap_endpoints_work_without_external_services(string environment)
    {
        await using var factory = new BootstrapFactory(environment);
        using var client = factory.CreateClient();

        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal("Healthy", await health.Content.ReadAsStringAsync());

        var info = await client.GetFromJsonAsync<JsonElement>("/api/v1/system/info");
        Assert.Equal(3, info.EnumerateObject().Count());
        Assert.Equal("CLIS API", info.GetProperty("name").GetString());
        Assert.Equal("Cloud Laboratory Information System", info.GetProperty("product").GetString());
        Assert.Equal("ok", info.GetProperty("status").GetString());

        Assert.False(factory.Services.GetRequiredService<IOptions<PersistenceOptions>>().Value.Enabled);
        Assert.False(factory.Services.GetRequiredService<IOptions<ObservabilityOptions>>().Value.Enabled);
        Assert.Null(factory.Services.GetService<ClisDbContext>());
        Assert.DoesNotContain(factory.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>(),
            service => service.GetType().FullName?.Contains("ApplicationInsights", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task OpenApi_is_only_mapped_in_Development(string environment, HttpStatusCode expected)
    {
        await using var factory = new BootstrapFactory(environment);
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            var document = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(document.GetProperty("paths").TryGetProperty("/api/v1/system/info", out _));
        }
    }

    [Theory]
    [InlineData("Development", "http://localhost:3000", true)]
    [InlineData("Development", "http://localhost:3001", false)]
    [InlineData("Development", "https://localhost:3000", false)]
    [InlineData("Development", "http://localhost:3000.evil.invalid", false)]
    [InlineData("Production", "http://localhost:3000", false)]
    public async Task Cors_only_allows_the_exact_Development_origin(string environment, string origin, bool allowed)
    {
        await using var factory = new BootstrapFactory(environment);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/system/info");
        request.Headers.Add("Origin", origin);
        var response = await client.SendAsync(request);

        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
        if (allowed)
        {
            Assert.Equal(origin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
            Assert.Contains("X-Correlation-ID", string.Join(',', response.Headers.GetValues("Access-Control-Expose-Headers")));
        }
    }

    [Fact]
    public async Task Development_preflight_allows_correlation_header_but_no_credentials()
    {
        await using var factory = new BootstrapFactory("Development");
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/system/info");
        request.Headers.Add("Origin", "http://localhost:3000");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "X-Correlation-ID");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("http://localhost:3000", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Theory]
    [InlineData("Development", "application/json")]
    [InlineData("Production", "application/json")]
    [InlineData("Development", "text/html")]
    public async Task Missing_routes_return_safe_problem_details(string environment, string accept)
    {
        await using var factory = new BootstrapFactory(environment);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/not-a-route/private-path?secret=do-not-return");
        request.Headers.Add("Accept", accept);
        request.Headers.Add("X-Correlation-ID", "test-request.123_abc-XYZ");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(404, problem.GetProperty("status").GetInt32());
        Assert.Equal("Not Found", problem.GetProperty("title").GetString());
        Assert.Equal("test-request.123_abc-XYZ", problem.GetProperty("correlationId").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        Assert.False(problem.TryGetProperty("instance", out _));
        Assert.False(problem.TryGetProperty("detail", out _));
        Assert.DoesNotContain("private-path", problem.ToString());
        Assert.DoesNotContain("do-not-return", problem.ToString());
    }

    [Fact]
    public async Task Valid_bounded_correlation_ids_are_echoed_unchanged()
    {
        await using var factory = new BootstrapFactory("Production");
        using var client = factory.CreateClient();
        var identifier = new string('a', 128);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Correlation-ID", identifier);

        var response = await client.SendAsync(request);

        Assert.Equal(identifier, Assert.Single(response.Headers.GetValues("X-Correlation-ID")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad id")]
    [InlineData("not/allowed")]
    [InlineData("comma,separated")]
    [InlineData("caf\u00e9")]
    [InlineData("\tinvalid")]
    public async Task Invalid_correlation_ids_are_replaced(string identifier)
    {
        await AssertReplacedAsync([identifier]);
    }

    [Fact]
    public async Task Oversized_correlation_ids_are_replaced() => await AssertReplacedAsync([new string('a', 129)]);

    [Fact]
    public async Task Multiple_correlation_ids_are_replaced() => await AssertReplacedAsync(["first", "second"]);

    [Fact]
    public async Task Missing_correlation_ids_are_generated()
    {
        await using var factory = new BootstrapFactory("Production");
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.Matches("^[a-f0-9]{32}$", Assert.Single(response.Headers.GetValues("X-Correlation-ID")));
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("text/html")]
    public async Task Exception_handler_returns_generic_problem_details_without_sensitive_exception_data(string accept)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddProblemDetails();
        await using var provider = services.BuildServiceProvider();
        var handler = new GlobalExceptionHandler(provider.GetRequiredService<IProblemDetailsService>(),
            NullLogger<GlobalExceptionHandler>.Instance);
        var context = new DefaultHttpContext { RequestServices = provider };
        context.Request.Headers.Accept = accept;
        context.Request.Path = "/sensitive-path";
        context.Response.Body = new MemoryStream();
        context.TraceIdentifier = "test-trace";

        var middleware = new CorrelationIdMiddleware(async requestContext =>
        {
            try
            {
                await ThrowAsync();
            }
            catch (InvalidOperationException exception)
            {
                Assert.True(await handler.TryHandleAsync(requestContext, exception, CancellationToken.None));
            }
        }, NullLogger<CorrelationIdMiddleware>.Instance);

        await middleware.InvokeAsync(context);
        context.Response.Body.Position = 0;
        var problem = await JsonSerializer.DeserializeAsync<JsonElement>(context.Response.Body);

        Assert.Equal(500, context.Response.StatusCode);
        Assert.Equal(500, problem.GetProperty("status").GetInt32());
        Assert.Equal("Internal Server Error", problem.GetProperty("title").GetString());
        Assert.Equal("test-trace", problem.GetProperty("traceId").GetString());
        Assert.Equal(context.Response.Headers["X-Correlation-ID"].ToString(), problem.GetProperty("correlationId").GetString());
        Assert.DoesNotContain("sensitive", problem.ToString());
        Assert.DoesNotContain("InvalidOperationException", problem.ToString());
        Assert.False(problem.TryGetProperty("detail", out _));
        Assert.False(problem.TryGetProperty("instance", out _));
    }

    private static Task ThrowAsync() => Task.FromException(new InvalidOperationException("sensitive exception /private/file patient-payload"));

    private static async Task AssertReplacedAsync(string[] identifiers)
    {
        await using var factory = new BootstrapFactory("Production");
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/not-a-route");
        request.Headers.TryAddWithoutValidation("X-Correlation-ID", identifiers);

        var response = await client.SendAsync(request);
        var actual = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.Matches("^[a-f0-9]{32}$", actual);
        Assert.DoesNotContain(actual, identifiers);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(actual, problem.GetProperty("correlationId").GetString());
    }
}

internal sealed class BootstrapFactory(string environment, IReadOnlyDictionary<string, string?>? overrides = null)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureServices(services => services.Configure<AzureAdOptions>(options =>
            options.AllowedClientIds = []));
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Persistence:Enabled"] = "false",
                ["ConnectionStrings:Clis"] = "",
                ["Observability:Enabled"] = "false",
                ["Observability:ConnectionString"] = "",
                ["APPLICATIONINSIGHTS_CONNECTION_STRING"] = "",
                ["AzureAd:Enabled"] = "false",
                ["AzureAd:TenantId"] = "",
                ["AzureAd:ClientId"] = "",
                ["AzureAd:Audience"] = "",
                ["Logging:LogLevel:Default"] = "None",
                ["Messaging:Enabled"] = "false",
                ["AccessStore:Enabled"] = "false"
            }).AddInMemoryCollection(overrides ?? new Dictionary<string, string?>()));
        return base.CreateHost(builder);
    }
}

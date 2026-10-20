using System.Data;
using Clis.Api.Configuration;
using Clis.Infrastructure;
using Clis.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Clis.Integration.Tests;

public sealed class InfrastructureConfigurationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Enabled_persistence_requires_a_connection_string(string? connectionString)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Persistence:Enabled"] = "true",
            ["ConnectionStrings:Clis"] = connectionString
        }).Build();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddClisInfrastructure(configuration));

        Assert.Equal("Enabled persistence requires ConnectionStrings:Clis.", exception.Message);
    }

    [Fact]
    public void Prepared_context_models_only_the_access_store_and_never_opens_a_connection()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Persistence:Enabled"] = "true",
            ["ConnectionStrings:Clis"] = "Server=localhost;Database=clis-bootstrap;Integrated Security=true;Encrypt=true"
        }).Build();
        var services = new ServiceCollection().AddClisInfrastructure(configuration);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ClisDbContext>();

        Assert.Equal("Microsoft.EntityFrameworkCore.SqlServer", context.Database.ProviderName);
        Assert.Equal(
            [
                "Clis.Infrastructure.Persistence.Access.MembershipGrantEventRow",
                "Clis.Infrastructure.Persistence.Access.MembershipGrantRow",
                "Clis.Infrastructure.Persistence.Access.SessionRecordRow",
                "Clis.Infrastructure.Persistence.Access.SignInTransactionRow"
            ],
            context.Model.GetEntityTypes().Select(entity => entity.Name).Order().ToArray());
        Assert.Equal(ConnectionState.Closed, context.Database.GetDbConnection().State);
    }

    [Fact]
    public async Task Base_fixture_clears_inherited_allowed_calling_applications()
    {
        var inheritedClientId = Guid.NewGuid().ToString();
        await using var factory = new BootstrapFactory("Production").WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["AzureAd:AllowedClientIds:0"] = inheritedClientId })));
        using var client = factory.CreateClient();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var options = factory.Services.GetRequiredService<IOptions<AzureAdOptions>>().Value;

        Assert.Equal(inheritedClientId, configuration["AzureAd:AllowedClientIds:0"]);
        Assert.Empty(options.AllowedClientIds);
        Assert.False(options.Enabled);
    }

    [Fact]
    public async Task Authentication_services_are_registered_but_identity_integration_is_disabled()
    {
        await using var factory = new BootstrapFactory("Production");
        using var client = factory.CreateClient();
        var options = factory.Services.GetRequiredService<IOptions<AzureAdOptions>>().Value;

        Assert.Equal(string.Empty, options.TenantId);
        Assert.Equal(string.Empty, options.ClientId);
        Assert.Equal(string.Empty, options.Audience);
        Assert.Empty(options.AllowedClientIds);
        Assert.False(options.Enabled);
        Assert.NotNull(factory.Services.GetService<Microsoft.AspNetCore.Authentication.IAuthenticationService>());
        var bearer = factory.Services.GetRequiredService<IOptionsMonitor<Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions>>()
            .Get(Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme);
        Assert.Null(bearer.Authority);
        Assert.Null(bearer.MetadataAddress);
        Assert.Null(bearer.ConfigurationManager);
    }
}

using Clis.Api.Security;
using Clis.Application.Access;
using Clis.Infrastructure;
using Clis.Infrastructure.Access;
using Clis.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Clis.Integration.Tests;

public sealed class KeyVaultWrappingConfigurationTests
{
    private const string KeyId = "https://synthetic-vault.vault.azure.net/keys/envelope/11111111111111111111111111111111";

    private static Dictionary<string, string?> Settings() => new()
    {
        ["KeyVaultWrapping:Enabled"] = "true",
        ["KeyVaultWrapping:SyntheticDevelopmentApproved"] = "true",
        ["KeyVaultWrapping:KeyId"] = KeyId,
        ["KeyVaultWrapping:VaultRegion"] = "westeurope"
    };

    private static HostApplicationBuilder Builder(string environment = "Development") =>
        Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true, EnvironmentName = environment });

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void Disabled_defaults_and_existing_access_store_flag_never_register_a_key_wrapper(string environment)
    {
        var builder = Builder(environment);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["AccessStore:Enabled"] = "true" });
        builder.Services.AddClisApiKeyWrapping(builder.Configuration, builder.Environment);
        using var provider = builder.Services.BuildServiceProvider();
        Assert.Null(provider.GetService<IKeyWrapper>());
    }

    [Theory]
    [InlineData("KeyVaultWrapping:SyntheticDevelopmentApproved", null)]
    [InlineData("KeyVaultWrapping:SyntheticDevelopmentApproved", "false")]
    [InlineData("KeyVaultWrapping:KeyId", "")]
    [InlineData("KeyVaultWrapping:KeyId", "https://example.invalid/keys/key/latest")]
    [InlineData("KeyVaultWrapping:VaultRegion", "")]
    [InlineData("KeyVaultWrapping:VaultRegion", "eastus")]
    public void Enabled_wrapping_fails_closed_without_valid_explicit_synthetic_configuration(string key, string? value)
    {
        var builder = Builder();
        var settings = Settings();
        settings[key] = value;
        builder.Configuration.AddInMemoryCollection(settings);
        var error = Assert.Throws<InvalidOperationException>(() => builder.Services.AddClisApiKeyWrapping(builder.Configuration, builder.Environment));
        Assert.DoesNotContain(KeyId, error.ToString());
        Assert.DoesNotContain(builder.Services, descriptor => descriptor.ServiceType == typeof(IKeyWrapper));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Synthetic_approval_is_not_production_or_real_identity_approval(string environment)
    {
        var builder = Builder(environment);
        builder.Configuration.AddInMemoryCollection(Settings());
        Assert.Throws<InvalidOperationException>(() => builder.Services.AddClisApiKeyWrapping(builder.Configuration, builder.Environment));
    }

    [Theory]
    [InlineData("westeurope")]
    [InlineData("northeurope")]
    [InlineData("germanywestcentral")]
    [InlineData("francecentral")]
    public void Explicit_synthetic_development_registers_the_adapter_without_token_or_network_calls(string region)
    {
        var builder = Builder();
        var settings = Settings();
        settings["KeyVaultWrapping:VaultRegion"] = region;
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddClisInfrastructure(builder.Configuration);
        builder.Services.AddClisApiKeyWrapping(builder.Configuration, builder.Environment);
        using var provider = builder.Services.BuildServiceProvider();
        Assert.IsType<KeyVaultKeyWrapper>(provider.GetRequiredService<IKeyWrapper>());
        Assert.Null(provider.GetService<ISecretProtector>());
        Assert.IsType<UnavailableAccessSessionStore>(provider.GetRequiredService<IAccessSessionStore>());
    }

    [Fact]
    public void The_Dev_environment_and_a_user_assigned_identity_register_the_adapter_without_network_calls()
    {
        var builder = Builder("Dev");
        var settings = Settings();
        settings["KeyVaultWrapping:UserAssignedClientId"] = "22222222-2222-2222-2222-222222222222";
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddClisApiKeyWrapping(builder.Configuration, builder.Environment);
        using var provider = builder.Services.BuildServiceProvider();
        Assert.IsType<KeyVaultKeyWrapper>(provider.GetRequiredService<IKeyWrapper>());
    }

    [Fact]
    public void Conflicting_wrapper_registration_is_rejected_not_silently_replaced()
    {
        var builder = Builder();
        builder.Configuration.AddInMemoryCollection(Settings());
        builder.Services.AddSingleton<IKeyWrapper>(_ => throw new InvalidOperationException());
        Assert.Throws<InvalidOperationException>(() => builder.Services.AddClisApiKeyWrapping(builder.Configuration, builder.Environment));
    }

    [Fact]
    public void Worker_cannot_resolve_unwrap_even_with_all_wrapping_and_access_store_flags_enabled()
    {
        var builder = Builder();
        var settings = Settings();
        settings["Persistence:Enabled"] = "true";
        settings["AccessStore:Enabled"] = "true";
        settings["ConnectionStrings:Clis"] = "Server=synthetic.invalid;Database=synthetic;Encrypt=True";
        builder.Configuration.AddInMemoryCollection(settings);
        WorkerHost.Configure(builder);
        using var host = builder.Build();
        using var scope = host.Services.CreateScope();
        Assert.Null(scope.ServiceProvider.GetService<IKeyWrapper>());
        Assert.Null(scope.ServiceProvider.GetService<ISecretProtector>());
        Assert.IsType<UnavailableAccessSessionStore>(scope.ServiceProvider.GetRequiredService<IAccessSessionStore>());
    }
}

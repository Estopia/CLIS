using Clis.Application.Access;
using Clis.Infrastructure;
using Clis.Infrastructure.Access;
using Clis.Infrastructure.Persistence;
using Clis.Infrastructure.Persistence.Access;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Clis.Integration.Tests;

public sealed class AccessStorePersistenceConfigurationTests
{
    private const string EncryptedConnection = "Server=design-time.invalid;Database=design-time;Authentication=Active Directory Default;Encrypt=True";

    private static Dictionary<string, string?> Enabled(string connection = EncryptedConnection) => new()
    {
        ["Persistence:Enabled"] = "true",
        ["ConnectionStrings:Clis"] = connection,
        ["AccessStore:Enabled"] = "true"
    };

    [Fact]
    public async Task Enabled_access_store_without_a_key_wrapper_fails_startup()
    {
        using var identity = new SyntheticIdentity();
        await using var factory = new BootstrapFactory("Production", Enabled())
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services => identity.Configure(services)));

        var failure = StartupRejection.Expect<OptionsValidationException>(factory);

        Assert.Contains("key wrapper", failure.Message);
    }

    [Fact]
    public async Task Enabled_access_store_with_a_key_wrapper_uses_the_SQL_store_without_connecting()
    {
        using var identity = new SyntheticIdentity();
        await using var factory = new BootstrapFactory("Production", Enabled())
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                identity.Configure(services);
                services.AddSingleton<IKeyWrapper, UnusedKeyWrapper>();
            }));
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();

        Assert.IsType<SqlAccessSessionStore>(scope.ServiceProvider.GetRequiredService<IAccessSessionStore>());
        Assert.IsType<EnvelopeSecretProtector>(scope.ServiceProvider.GetRequiredService<ISecretProtector>());
        Assert.IsType<SqlMembershipPermissionStore>(scope.ServiceProvider.GetRequiredService<IMembershipPermissionStore>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<MembershipGrantService>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_default_and_persistence_only_hosts_keep_the_deny_all_membership_store(bool persistenceOnly)
    {
        var settings = persistenceOnly
            ? new Dictionary<string, string?> { ["Persistence:Enabled"] = "true", ["ConnectionStrings:Clis"] = EncryptedConnection }
            : null;
        await using var factory = new BootstrapFactory("Production", settings);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();

        var store = scope.ServiceProvider.GetRequiredService<IMembershipPermissionStore>();

        Assert.IsNotType<SqlMembershipPermissionStore>(store);
        Assert.Equal("UnavailableMembershipStore", store.GetType().Name);
        Assert.False(await store.HasPermissionAsync(new AccessSubject(Guid.NewGuid(), Guid.NewGuid()),
            new LaboratoryScope(Guid.NewGuid(), Guid.NewGuid()), LaboratoryPermission.Read, default));
    }

    [Theory]
    [InlineData("Server=design-time.invalid;Database=design-time;Encrypt=False")]
    [InlineData("Server=design-time.invalid;Database=design-time;Encrypt=Optional")]
    public void Unencrypted_connections_are_rejected_when_persistence_is_enabled(string connection)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Enabled(connection)).Build();

        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddClisInfrastructure(configuration));

        Assert.Equal("Enabled persistence requires an encrypted SQL connection.", exception.Message);
    }

    [Theory]
    [InlineData("Server=design-time.invalid;Database=design-time;Encrypt=True;TrustServerCertificate=True")]
    [InlineData("Server=design-time.invalid;Database=design-time;Encrypt=Strict;TrustServerCertificate=true")]
    public void Enabled_access_store_rejects_a_connection_that_trusts_any_server_certificate(string connection)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Enabled(connection)).Build();

        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddClisInfrastructure(configuration));

        Assert.Equal("Enabled access store requires server certificate validation.", exception.Message);
    }

    [Fact]
    public void Persistence_alone_does_not_impose_the_access_store_certificate_rule()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Persistence:Enabled"] = "true",
            ["ConnectionStrings:Clis"] = "Server=design-time.invalid;Database=design-time;Encrypt=True;TrustServerCertificate=True"
        }).Build();

        new ServiceCollection().AddClisInfrastructure(configuration);
    }

    [Fact]
    public void Infrastructure_alone_never_registers_secret_protection_or_the_SQL_store_even_when_the_access_store_is_enabled()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Enabled()).Build();
        var services = new ServiceCollection().AddClisInfrastructure(configuration);
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        Assert.IsType<UnavailableAccessSessionStore>(scope.ServiceProvider.GetRequiredService<IAccessSessionStore>());
        Assert.Null(scope.ServiceProvider.GetService<ISecretProtector>());
        Assert.DoesNotContain(services, descriptor => descriptor.ImplementationType == typeof(SqlAccessSessionStore));
        Assert.DoesNotContain(services, descriptor => descriptor.ImplementationType == typeof(SqlMembershipPermissionStore));
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(MembershipGrantService));
    }

    [Fact]
    public void Enabled_access_store_without_persistence_is_rejected_instead_of_falling_back()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Persistence:Enabled"] = "false",
            ["AccessStore:Enabled"] = "true"
        }).Build();

        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddClisInfrastructure(configuration));

        Assert.Equal("Enabled access store requires enabled persistence.", exception.Message);
    }

    [Fact]
    public void Disabled_defaults_resolve_the_unavailable_store_and_never_build_a_database_context()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Persistence:Enabled"] = "false",
            ["AccessStore:Enabled"] = "false"
        }).Build();
        using var provider = new ServiceCollection().AddClisInfrastructure(configuration).BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        Assert.IsType<UnavailableAccessSessionStore>(scope.ServiceProvider.GetRequiredService<IAccessSessionStore>());
        Assert.Null(scope.ServiceProvider.GetService<ClisDbContext>());
    }

    [Fact]
    public void Persistence_without_the_access_store_keeps_the_unavailable_store()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Persistence:Enabled"] = "true",
            ["ConnectionStrings:Clis"] = EncryptedConnection
        }).Build();
        using var provider = new ServiceCollection().AddClisInfrastructure(configuration).BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        Assert.IsType<UnavailableAccessSessionStore>(scope.ServiceProvider.GetRequiredService<IAccessSessionStore>());
    }

    private sealed class UnusedKeyWrapper : IKeyWrapper
    {
        public Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<byte[]> UnwrapAsync(WrappedKey key, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

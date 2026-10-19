using System.Security.Cryptography;
using Clis.Api.Configuration;
using Clis.Api.Security;
using Clis.Application.Access;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Clis.Integration.Tests;

public sealed class DelegatedTokenValidatorTests : IDisposable
{
    private readonly SyntheticIdentity identity = new();

    [Fact]
    public async Task A_valid_delegated_token_yields_the_subject_derived_from_its_claims()
    {
        var validator = CreateValidator(enabled: true);
        var result = await validator.ValidateAsync(identity.UserToken(), default);

        Assert.NotNull(result);
        Assert.Equal(identity.Tenant, result.Subject.TenantId);
        Assert.Equal(identity.Subject, result.Subject.ObjectId);
        Assert.True(result.ExpiresAt > DateTimeOffset.UtcNow);
    }

    public static TheoryData<string> Faults() => new()
    {
        "missing-scope", "wrong-scope", "tenant", "subject", "caller", "legacy-caller", "version", "duplicate-subject", "garbage",
        "missing-tenant", "missing-subject", "missing-caller", "duplicate-tenant", "duplicate-caller"
    };

    [Theory]
    [MemberData(nameof(Faults))]
    public async Task Invalid_tokens_are_rejected_without_exceptions(string fault)
    {
        var validator = CreateValidator(enabled: true);
        var token = fault == "garbage" ? "not-a-token" : identity.UserToken(claims =>
        {
            switch (fault)
            {
                case "missing-scope": claims.Remove("scp"); break;
                case "wrong-scope": claims["scp"] = "another.scope"; break;
                case "tenant": claims["tid"] = Guid.NewGuid().ToString(); break;
                case "subject": claims["oid"] = Guid.Empty.ToString(); break;
                case "caller": claims["azp"] = Guid.NewGuid().ToString(); break;
                case "legacy-caller": claims.Remove("azp"); claims["appid"] = identity.UserClient.ToString(); break;
                case "version": claims["ver"] = "1.0"; break;
                case "duplicate-subject": claims["oid"] = new[] { identity.Subject.ToString(), Guid.NewGuid().ToString() }; break;
                case "missing-tenant": claims.Remove("tid"); break;
                case "missing-subject": claims.Remove("oid"); break;
                case "missing-caller": claims.Remove("azp"); break;
                case "duplicate-tenant": claims["tid"] = new[] { identity.Tenant.ToString(), identity.Tenant.ToString() }; break;
                case "duplicate-caller": claims["azp"] = new[] { identity.UserClient.ToString(), Guid.NewGuid().ToString() }; break;
            }
        });

        Assert.Null(await validator.ValidateAsync(token, default));
    }

    public static TheoryData<string> TokenLevelFaults() => new()
    {
        "bad-signature", "wrong-issuer", "wrong-audience", "expired", "alg-none", "alg-rs512", "alg-hs256"
    };

    [Theory]
    [MemberData(nameof(TokenLevelFaults))]
    public async Task Tokens_failing_signature_issuer_audience_lifetime_or_algorithm_checks_are_rejected(string fault)
    {
        using var otherKey = RSA.Create(2048);
        var validator = CreateValidator(enabled: true);
        var token = identity.UserToken(
            lifetime: fault == "expired" ? TimeSpan.FromSeconds(-60) : null,
            shape: descriptor =>
            {
                switch (fault)
                {
                    case "bad-signature":
                        descriptor.SigningCredentials = new SigningCredentials(
                            new RsaSecurityKey(otherKey) { KeyId = "synthetic-test" }, SecurityAlgorithms.RsaSha256);
                        break;
                    case "wrong-issuer": descriptor.Issuer = $"https://login.microsoftonline.com/{Guid.NewGuid()}/v2.0"; break;
                    case "wrong-audience": descriptor.Audience = Guid.NewGuid().ToString(); break;
                    case "alg-none": descriptor.SigningCredentials = null; break;
                    case "alg-rs512": descriptor.SigningCredentials = identity.Credentials(SecurityAlgorithms.RsaSha512); break;
                    case "alg-hs256":
                        descriptor.SigningCredentials = new SigningCredentials(
                            new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) { KeyId = "synthetic-test" },
                            SecurityAlgorithms.HmacSha256);
                        break;
                }
            });

        Assert.Null(await validator.ValidateAsync(token, default));
    }

    [Fact]
    public async Task A_token_that_expired_within_the_clock_skew_is_still_accepted()
    {
        var validator = CreateValidator(enabled: true);
        Assert.NotNull(await validator.ValidateAsync(identity.UserToken(lifetime: TimeSpan.FromSeconds(-10)), default));
    }

    [Fact]
    public async Task Disabled_authentication_never_validates_a_signed_token() =>
        Assert.Null(await CreateValidator(enabled: false).ValidateAsync(identity.UserToken(), default));

    [Fact]
    public async Task Signing_metadata_failures_surface_only_as_unavailable()
    {
        var validator = CreateValidator(enabled: true, new FailingConfigurationManager(new InvalidOperationException("synthetic-metadata-detail")));
        var error = await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => validator.ValidateAsync(identity.UserToken(), default));
        Assert.DoesNotContain("synthetic-metadata-detail", error.ToString());
    }

    [Fact]
    public async Task A_metadata_timeout_without_caller_cancellation_surfaces_as_unavailable()
    {
        var validator = CreateValidator(enabled: true, new FailingConfigurationManager(new TaskCanceledException("synthetic-timeout-detail")));
        var error = await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => validator.ValidateAsync(identity.UserToken(), default));
        Assert.DoesNotContain("synthetic-timeout-detail", error.ToString());
    }

    [Fact]
    public async Task Caller_cancellation_during_the_metadata_fetch_still_propagates()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var validator = CreateValidator(enabled: true, new FailingConfigurationManager(new OperationCanceledException(source.Token)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => validator.ValidateAsync(identity.UserToken(), source.Token));
    }

    public void Dispose() => identity.Dispose();

    private DelegatedTokenValidator CreateValidator(bool enabled, IConfigurationManager<OpenIdConnectConfiguration>? metadata = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddClisAccessControl();
        identity.ConfigureAzureAd(services);
        services.PostConfigure<AzureAdOptions>(options => options.Enabled = enabled);
        identity.ConfigureJwt(services, JwtBearerDefaults.AuthenticationScheme);
        if (metadata is not null)
        {
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options => options.ConfigurationManager = metadata);
        }

        services.AddSingleton<DelegatedTokenValidator>();
        return services.BuildServiceProvider().GetRequiredService<DelegatedTokenValidator>();
    }

    private sealed class FailingConfigurationManager(Exception failure) : IConfigurationManager<OpenIdConnectConfiguration>
    {
        public Task<OpenIdConnectConfiguration> GetConfigurationAsync(CancellationToken cancel) => throw failure;

        public void RequestRefresh()
        {
        }
    }
}

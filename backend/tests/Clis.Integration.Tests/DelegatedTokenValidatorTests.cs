using Clis.Api.Configuration;
using Clis.Api.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
        "missing-scope", "wrong-scope", "tenant", "subject", "caller", "legacy-caller", "version", "duplicate-subject", "garbage"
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
            }
        });

        Assert.Null(await validator.ValidateAsync(token, default));
    }

    [Fact]
    public async Task Disabled_authentication_never_validates_a_signed_token() =>
        Assert.Null(await CreateValidator(enabled: false).ValidateAsync(identity.UserToken(), default));

    public void Dispose() => identity.Dispose();

    private DelegatedTokenValidator CreateValidator(bool enabled)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddClisAccessControl();
        identity.ConfigureAzureAd(services);
        services.PostConfigure<AzureAdOptions>(options => options.Enabled = enabled);
        identity.ConfigureJwt(services, JwtBearerDefaults.AuthenticationScheme);
        services.AddSingleton<DelegatedTokenValidator>();
        return services.BuildServiceProvider().GetRequiredService<DelegatedTokenValidator>();
    }
}

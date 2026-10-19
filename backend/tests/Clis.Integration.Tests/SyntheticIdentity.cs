using System.Security.Cryptography;
using Clis.Api.Configuration;
using Clis.Api.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Clis.Integration.Tests;

internal sealed class SyntheticIdentity : IDisposable
{
    private readonly RSA signingKey = RSA.Create(2048);
    public Guid Tenant { get; } = Guid.NewGuid();
    public Guid Api { get; } = Guid.NewGuid();
    public Guid UserClient { get; } = Guid.NewGuid();
    public Guid Subject { get; } = Guid.NewGuid();
    public string Issuer => $"https://login.microsoftonline.com/{Tenant}/v2.0";

    public string UserToken(Action<Dictionary<string, object>>? mutate = null, TimeSpan? lifetime = null) =>
        Create(new Dictionary<string, object>
        {
            ["tid"] = Tenant.ToString(),
            ["oid"] = Subject.ToString(),
            ["ver"] = "2.0",
            ["scp"] = AccessControlRegistration.DelegatedScope,
            ["azp"] = UserClient.ToString()
        }, mutate, lifetime);

    public Guid WorkloadClient { get; } = Guid.NewGuid();
    public Guid SecondWorkloadClient { get; } = Guid.NewGuid();

    public string WorkloadToken(Action<Dictionary<string, object>>? mutate = null) =>
        Create(new Dictionary<string, object>
        {
            ["tid"] = Tenant.ToString(),
            ["oid"] = Guid.NewGuid().ToString(),
            ["ver"] = "2.0",
            ["roles"] = new[] { AccessStoreOptions.RequiredRole },
            ["azp"] = WorkloadClient.ToString()
        }, mutate, null);

    public string WorkloadTokenFor(Guid client) => WorkloadToken(claims => claims["azp"] = client.ToString());

    public void Configure(IServiceCollection services, bool accessStoreEnabled = true, int permitLimit = 600)
    {
        ConfigureAzureAd(services);
        services.PostConfigure<AccessStoreOptions>(options =>
        {
            options.Enabled = accessStoreEnabled;
            options.WorkloadClientIds = [WorkloadClient.ToString(), SecondWorkloadClient.ToString()];
            options.PermitLimitPerMinute = permitLimit;
        });
        ConfigureJwt(services, JwtBearerDefaults.AuthenticationScheme);
        ConfigureJwt(services, AccessStoreRegistration.WorkloadScheme);
    }

    internal string Create(Dictionary<string, object> claims, Action<Dictionary<string, object>>? mutate, TimeSpan? lifetime)
    {
        mutate?.Invoke(claims);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Api.ToString(),
            Claims = claims,
            IssuedAt = DateTime.UtcNow.AddMinutes(-1),
            NotBefore = DateTime.UtcNow.AddMinutes(-1),
            Expires = DateTime.UtcNow + (lifetime ?? TimeSpan.FromMinutes(10)),
            SigningCredentials = new SigningCredentials(
                new RsaSecurityKey(signingKey) { KeyId = "synthetic-test" }, SecurityAlgorithms.RsaSha256)
        };
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
    }

    public void ConfigureJwt(IServiceCollection services, string scheme) =>
        services.PostConfigure<JwtBearerOptions>(scheme, options =>
        {
            var metadata = new OpenIdConnectConfiguration { Issuer = Issuer };
            metadata.SigningKeys.Add(new RsaSecurityKey(signingKey.ExportParameters(false)) { KeyId = "synthetic-test" });
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(metadata);
            options.Backchannel = new HttpClient(new RejectNetworkHandler());
        });

    public void ConfigureAzureAd(IServiceCollection services) =>
        services.PostConfigure<AzureAdOptions>(options =>
        {
            options.Enabled = true;
            options.TenantId = Tenant.ToString();
            options.ClientId = Api.ToString();
            options.Audience = Api.ToString();
            options.AllowedClientIds = [UserClient.ToString()];
        });

    public void Dispose() => signingKey.Dispose();

    private sealed class RejectNetworkHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Authentication tests must not perform network requests.");
    }
}

using System.Security.Claims;
using Clis.Api.Configuration;
using Clis.Application.Access;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Clis.Api.Security;

public sealed record ValidatedDelegatedToken(AccessSubject Subject, DateTimeOffset ExpiresAt);

/// <summary>Validates a delegated user access token received in a request body, using the same rules as the bearer handler.</summary>
public sealed class DelegatedTokenValidator(IOptionsMonitor<JwtBearerOptions> bearer, IOptions<AzureAdOptions> azure)
{
    public async Task<ValidatedDelegatedToken?> ValidateAsync(string token, CancellationToken cancellationToken)
    {
        var identity = azure.Value;
        if (!identity.Enabled || string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var options = bearer.Get(JwtBearerDefaults.AuthenticationScheme);
        var parameters = options.TokenValidationParameters.Clone();
        if (options.ConfigurationManager is { } manager)
        {
            try
            {
                parameters.IssuerSigningKeys = (await manager.GetConfigurationAsync(cancellationToken)).SigningKeys;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                throw new AccessStoreUnavailableException();
            }
        }

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, parameters);
        if (!result.IsValid || result.SecurityToken is not JsonWebToken validated)
        {
            return null;
        }

        var principal = new ClaimsPrincipal(result.ClaimsIdentity);
        return AccessControlRegistration.HasDelegatedScope(principal) &&
            AccessTokenRules.TryGetSubject(principal, identity, out var subject)
            ? new ValidatedDelegatedToken(subject, new DateTimeOffset(validated.ValidTo, TimeSpan.Zero))
            : null;
    }
}

# API-Owned Access Store Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. This document is a plan, not permission to run it: implementation needs the user's separate explicit authorisation, and Tasks 7 and 8 each stop at a named approval gate.

**Goal:** Make the .NET API the sole owner of durable browser-session, sign-in-transaction and laboratory-membership state, reached by the Next.js BFF through a narrowly authenticated internal contract, with every runtime default still disconnected and fail-closed.

**Architecture:** The BFF keeps OIDC and the opaque cookie. A new `AccessStoreClient` implements the existing TypeScript `AuthStore` contract over HTTPS to `/internal/v1/access/*`. The API authenticates the BFF as a separate workload identity (own JWT scheme, app role, approved `azp` list) and, for sign-in completion only, independently validates the delegated user token carried in the request body. Persistence uses EF Core SQL Server with conditional-update transactions, AES-256-GCM envelope encryption behind an `IKeyWrapper` port, and a Worker cleanup service.

**Tech Stack:** .NET 10, ASP.NET Core, EF Core SQL Server 10.0.13, xUnit, Next.js/TypeScript with Node's built-in test runner, pinned pnpm.

**Spec:** [API-Owned Access Store Design](../specs/2026-10-19-api-owned-access-store-design.md). Executors read the spec and this plan together; the spec governs on any conflict.

## Global Constraints

- Early Development. Not for clinical use. Synthetic data only. Never put real tenant, subscription, application, object or credential values into source, tests, logs, screenshots or docs.
- Default startup and every default test stay independent of Azure, SQL, Docker and credentials. `AzureAd:Enabled=false`, `Persistence:Enabled=false` and `AccessStore:Enabled=false` remain the shipped defaults.
- No Azure authentication, Entra change, deployment, remote validation, push, new branch or worktree. Local Bicep compilation is unaffected.
- No in-memory, filesystem or process-local fallback may ever produce a runnable authenticated identity. Test doubles live only in test assemblies.
- No EF InMemory provider as evidence for SQL semantics. SQL tests run only on an approved SQL Server x64 host (Gate A).
- Domain, Application and Contracts projects have no package references (enforced by `ArchitectureTests`). Domain stays free of SQL, HTTP and identity-provider dependencies.
- Do not log request or response bodies, cookies, authorisation headers, tokens, connection strings, state, nonce, PKCE verifier or raw callback queries.
- British English in prose and UI copy. Use pnpm, Node 24.x and the pinned .NET SDK. Set telemetry opt-outs before tooling: `NEXT_TELEMETRY_DISABLED=1`, `IBM_TELEMETRY_DISABLED=true`, `DOTNET_CLI_TELEMETRY_OPTOUT=1`.
- Preserve the original PRD unchanged. Never claim a test passed that was not run. Record unrun checks as unrun.
- The user explicitly authorised commits earlier in this project; commit each task as written. Do not push.

## Approval Gates (hard stops)

- **Gate A (before Task 7):** the user approves and provisions an x64 SQL Server test host and supplies `CLIS_TEST_SQL_CONNECTION` (a synthetic-only instance whose login may `CREATE DATABASE`). Do not provision one, use Docker without the user's decision, or fall back to EF InMemory.
- **Gate B (before Task 8):** the user approves the membership processing purpose, legal basis and a concrete retention schedule for grant events.
- **Not covered anywhere in this plan (separate approvals, spec "Verification And Release Gates" item 6):** private workload credentials, API app role/consent/assignment in Entra, the key-management provider, local HTTPS and the exact Entra redirect change, runtime wiring of the BFF engine, an operator front-end for grants, and live sign-in.

## File Structure

Create:

- `backend/src/Clis.Contracts/Access/AccessStoreContracts.cs`: wire DTOs shared with the BFF client.
- `backend/src/Clis.Application/Access/AccessDigest.cs`, `AccessLifetimes.cs`, `AccessStoreUnavailableException.cs`, `IAccessSessionStore.cs`, `ISecretProtector.cs`: ports and rules, no packages.
- `backend/src/Clis.Infrastructure/Access/EnvelopeSecretProtector.cs`, `UnavailableAccessSessionStore.cs`.
- `backend/src/Clis.Api/Configuration/AccessStoreOptions.cs`; `Security/AccessTokenRules.cs`, `DelegatedTokenValidator.cs`, `AccessStoreRegistration.cs`; `Endpoints/AccessStoreEndpoints.cs`.
- `backend/src/Clis.Infrastructure/Persistence/Access/` (Task 7/8): rows, configurations, `SqlAccessSessionStore.cs`, `SqlMembershipPermissionStore.cs`, `MembershipGrantService.cs`, `AccessCleanup.cs`; `Persistence/Migrations/` (generated).
- `backend/src/Clis.Worker/AccessCleanupService.cs` (Task 9).
- `apps/web/src/lib/auth/access-store-client.ts` and `.test.ts`.
- Tests under `backend/tests/Clis.Application.Tests/` and `backend/tests/Clis.Integration.Tests/`, including shared helpers `SyntheticIdentity.cs`, `AccessStoreHost.cs`, `RecordingAccessSessionStore.cs`, `SqlTestDatabase.cs`.

Modify: `AccessControlRegistration.cs`, `Program.cs` (Api), `DependencyInjection.cs`, `ClisDbContext.cs`, `Directory.Packages.props`, three `.csproj` files, `apps/web/src/lib/auth/bff.ts` (clock-skew tolerance), and docs in Task 10.

`AccessControlTests.cs` is **not** refactored; new tests use the new `SyntheticIdentity` helper (avoids churning a 500-line passing suite).

---

### Task 1: Contracts, ports and digest rules

**Files:**

- Create: `backend/src/Clis.Contracts/Access/AccessStoreContracts.cs`
- Create: `backend/src/Clis.Application/Access/AccessDigest.cs`, `AccessLifetimes.cs`, `AccessStoreUnavailableException.cs`, `IAccessSessionStore.cs`
- Test: `backend/tests/Clis.Application.Tests/AccessDigestTests.cs`

**Interfaces:**

- Produces (used by every later task):
  - `AccessDigest.IsValid(string? value) : bool`: exactly 64 lowercase hex characters (the BFF's SHA-256 hex digest shape).
  - `AccessLifetimes.Transaction = 5 min`, `AccessLifetimes.Session = 15 min`.
  - `AccessStoreUnavailableException : Exception` with a fixed message.
  - `IAccessSessionStore` and its records (below).
  - Wire records in `Clis.Contracts.Access`.

- [ ] **Step 1: Write the failing test**

```csharp
// backend/tests/Clis.Application.Tests/AccessDigestTests.cs
using Clis.Application.Access;

namespace Clis.Application.Tests;

public sealed class AccessDigestTests
{
    [Fact]
    public void Lowercase_sha256_hex_is_valid() =>
        Assert.True(AccessDigest.IsValid(new string('a', 32) + new string('0', 32)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    public void Missing_or_short_values_are_invalid(string? value) => Assert.False(AccessDigest.IsValid(value));

    [Fact]
    public void Uppercase_non_hex_and_overlong_values_are_invalid()
    {
        Assert.False(AccessDigest.IsValid(new string('A', 64)));
        Assert.False(AccessDigest.IsValid(new string('g', 64)));
        Assert.False(AccessDigest.IsValid(new string('a', 65)));
        Assert.False(AccessDigest.IsValid(new string('a', 63) + "/"));
    }

    [Fact]
    public void Lifetimes_match_the_spec() =>
        Assert.Equal((TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)),
            (AccessLifetimes.Transaction, AccessLifetimes.Session));
}
```

- [ ] **Step 2: Run to verify it fails**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Application.Tests --filter FullyQualifiedName~AccessDigestTests`
Expected: build FAIL, `AccessDigest` does not exist.

- [ ] **Step 3: Implement**

```csharp
// backend/src/Clis.Application/Access/AccessDigest.cs
namespace Clis.Application.Access;

public static class AccessDigest
{
    public const int Length = 64;

    public static bool IsValid(string? value) =>
        value is { Length: Length } && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
}
```

```csharp
// backend/src/Clis.Application/Access/AccessLifetimes.cs
namespace Clis.Application.Access;

public static class AccessLifetimes
{
    public static readonly TimeSpan Transaction = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan Session = TimeSpan.FromMinutes(15);
}
```

```csharp
// backend/src/Clis.Application/Access/AccessStoreUnavailableException.cs
namespace Clis.Application.Access;

public sealed class AccessStoreUnavailableException : Exception
{
    public AccessStoreUnavailableException() : base("The access store is unavailable.") { }
}
```

```csharp
// backend/src/Clis.Application/Access/IAccessSessionStore.cs
namespace Clis.Application.Access;

public sealed record NewSignInTransaction(string Digest, string State, string Nonce, string CodeVerifier);

public sealed record ClaimedSignInTransaction(
    string State, string Nonce, string CodeVerifier, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

public sealed record SignInCompletion(
    string TransactionDigest, string SessionDigest, string? PreviousSessionDigest,
    AccessSubject Subject, string AccessToken, DateTimeOffset ExpiresAt);

public sealed record StoredSession(
    AccessSubject Subject, string AccessToken, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

/// <summary>Atomic across API instances. Implementations throw <see cref="AccessStoreUnavailableException"/> on any infrastructure failure.</summary>
public interface IAccessSessionStore
{
    Task<bool> CreateTransactionAsync(NewSignInTransaction transaction, CancellationToken cancellationToken);
    Task<ClaimedSignInTransaction?> ClaimTransactionAsync(string transactionDigest, CancellationToken cancellationToken);
    Task<bool> CompleteSignInAsync(SignInCompletion completion, CancellationToken cancellationToken);
    Task CancelSignInAsync(string transactionDigest, CancellationToken cancellationToken);
    Task<StoredSession?> GetSessionAsync(string sessionDigest, CancellationToken cancellationToken);
    Task DeleteSessionAsync(string sessionDigest, CancellationToken cancellationToken);
}
```

```csharp
// backend/src/Clis.Contracts/Access/AccessStoreContracts.cs
namespace Clis.Contracts.Access;

public sealed record CreateSignInTransactionRequest(string TransactionDigest, string State, string Nonce, string CodeVerifier);

public sealed record ClaimedSignInTransactionResponse(
    string State, string Nonce, string CodeVerifier, long CreatedAtUnixMilliseconds, long ExpiresAtUnixMilliseconds);

public sealed record CompleteSignInRequest(
    string TransactionDigest, string SessionDigest, string? PreviousSessionDigest, string AccessToken);

public sealed record StoredSessionResponse(
    string TenantId, string ObjectId, string AccessToken, long CreatedAtUnixMilliseconds, long ExpiresAtUnixMilliseconds);
```

- [ ] **Step 4: Run to verify pass, plus architecture guards**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Application.Tests backend/tests/Clis.Domain.Tests`
Expected: PASS (the Domain `ArchitectureTests` confirm Application/Contracts gained no packages or references).

- [ ] **Step 5: Commit**

```bash
git add backend/src/Clis.Contracts/Access backend/src/Clis.Application/Access backend/tests/Clis.Application.Tests/AccessDigestTests.cs
git commit -m "feat: add access store contracts and ports"
```

---

### Task 2: Envelope encryption

**Files:**

- Create: `backend/src/Clis.Application/Access/ISecretProtector.cs`
- Create: `backend/src/Clis.Infrastructure/Access/EnvelopeSecretProtector.cs`
- Test: `backend/tests/Clis.Integration.Tests/EnvelopeSecretProtectorTests.cs` (the test-only `TestKeyWrapper` lives here)

**Interfaces:**

- Consumes: `AccessStoreUnavailableException` (Task 1).
- Produces:
  - `WrappedKey(byte[] Value, string KeyVersion)`, `IKeyWrapper { Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken); Task<byte[]> UnwrapAsync(WrappedKey key, CancellationToken); }`
  - `ProtectedSecret(byte[] Ciphertext, byte[] Nonce, byte[] Tag, WrappedKey WrappedKey)`
  - `ISecretProtector { Task<ProtectedSecret> ProtectAsync(byte[] plaintext, string purpose, CancellationToken); Task<byte[]> UnprotectAsync(ProtectedSecret secret, string purpose, CancellationToken); }`. `purpose` is bound as AES-GCM associated data (the spec's table/record/schema binding, e.g. `access.session|<digest>|v1`).
  - No production `IKeyWrapper` exists (the provider is gated). `AccessStore:Enabled=true` without a registered wrapper fails startup (Task 7).

- [ ] **Step 1: Write the failing test**

```csharp
// backend/tests/Clis.Integration.Tests/EnvelopeSecretProtectorTests.cs
using System.Security.Cryptography;
using System.Text;
using Clis.Application.Access;
using Clis.Infrastructure.Access;

namespace Clis.Integration.Tests;

public sealed class EnvelopeSecretProtectorTests
{
    private static readonly byte[] Secret = Encoding.UTF8.GetBytes("synthetic-access-token-value");

    [Fact]
    public async Task Round_trips_and_does_not_store_plaintext_or_the_key()
    {
        var wrapper = new TestKeyWrapper();
        var protector = new EnvelopeSecretProtector(wrapper);
        var protectedSecret = await protector.ProtectAsync(Secret, "access.session|a|v1", default);

        Assert.DoesNotContain("synthetic-access-token", Encoding.UTF8.GetString(protectedSecret.Ciphertext));
        Assert.Equal(Secret.Length, protectedSecret.Ciphertext.Length);
        Assert.Equal(12, protectedSecret.Nonce.Length);
        Assert.Equal(16, protectedSecret.Tag.Length);
        Assert.Equal("test-key-v1", protectedSecret.WrappedKey.KeyVersion);
        Assert.Equal(Secret, await protector.UnprotectAsync(protectedSecret, "access.session|a|v1", default));
    }

    [Fact]
    public async Task Every_protection_uses_a_fresh_key_and_nonce()
    {
        var protector = new EnvelopeSecretProtector(new TestKeyWrapper());
        var first = await protector.ProtectAsync(Secret, "p", default);
        var second = await protector.ProtectAsync(Secret, "p", default);
        Assert.NotEqual(first.Nonce, second.Nonce);
        Assert.NotEqual(first.WrappedKey.Value, second.WrappedKey.Value);
        Assert.NotEqual(first.Ciphertext, second.Ciphertext);
    }

    [Fact]
    public async Task A_different_purpose_or_tampering_is_rejected_as_unavailable()
    {
        var protector = new EnvelopeSecretProtector(new TestKeyWrapper());
        var sealedSecret = await protector.ProtectAsync(Secret, "access.session|a|v1", default);

        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() =>
            protector.UnprotectAsync(sealedSecret, "access.session|b|v1", default));

        var tampered = sealedSecret with { Ciphertext = [.. sealedSecret.Ciphertext] };
        tampered.Ciphertext[0] ^= 1;
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() =>
            protector.UnprotectAsync(tampered, "access.session|a|v1", default));
    }

    [Fact]
    public async Task Key_service_failures_surface_only_as_unavailable()
    {
        var wrapper = new TestKeyWrapper { Fail = true };
        var protector = new EnvelopeSecretProtector(wrapper);
        var error = await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => protector.ProtectAsync(Secret, "p", default));
        Assert.DoesNotContain("synthetic-key-service-detail", error.ToString());
    }

    private sealed class TestKeyWrapper : IKeyWrapper
    {
        private readonly byte[] keyEncryptionKey = RandomNumberGenerator.GetBytes(32);
        public bool Fail { get; init; }

        public Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken)
        {
            if (Fail) throw new InvalidOperationException("synthetic-key-service-detail");
            var nonce = RandomNumberGenerator.GetBytes(12);
            var ciphertext = new byte[dataKey.Length];
            var tag = new byte[16];
            using var aes = new AesGcm(keyEncryptionKey, 16);
            aes.Encrypt(nonce, dataKey, ciphertext, tag);
            return Task.FromResult(new WrappedKey([.. nonce, .. tag, .. ciphertext], "test-key-v1"));
        }

        public Task<byte[]> UnwrapAsync(WrappedKey key, CancellationToken cancellationToken)
        {
            if (Fail) throw new InvalidOperationException("synthetic-key-service-detail");
            var value = key.Value;
            var plaintext = new byte[value.Length - 28];
            using var aes = new AesGcm(keyEncryptionKey, 16);
            aes.Decrypt(value[..12], value[28..], value[12..28], plaintext);
            return Task.FromResult(plaintext);
        }
    }
}
```

- [ ] **Step 2: Run to verify it fails**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter FullyQualifiedName~EnvelopeSecretProtectorTests`
Expected: build FAIL, `EnvelopeSecretProtector` does not exist.

- [ ] **Step 3: Implement**

```csharp
// backend/src/Clis.Application/Access/ISecretProtector.cs
namespace Clis.Application.Access;

public sealed record WrappedKey(byte[] Value, string KeyVersion);

public sealed record ProtectedSecret(byte[] Ciphertext, byte[] Nonce, byte[] Tag, WrappedKey WrappedKey);

/// <summary>Wraps a data-encryption key with a key-encryption key held outside SQL and the repository.</summary>
public interface IKeyWrapper
{
    Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken);
    Task<byte[]> UnwrapAsync(WrappedKey key, CancellationToken cancellationToken);
}

public interface ISecretProtector
{
    Task<ProtectedSecret> ProtectAsync(byte[] plaintext, string purpose, CancellationToken cancellationToken);
    Task<byte[]> UnprotectAsync(ProtectedSecret secret, string purpose, CancellationToken cancellationToken);
}
```

```csharp
// backend/src/Clis.Infrastructure/Access/EnvelopeSecretProtector.cs
using System.Security.Cryptography;
using System.Text;
using Clis.Application.Access;

namespace Clis.Infrastructure.Access;

public sealed class EnvelopeSecretProtector(IKeyWrapper keyWrapper) : ISecretProtector
{
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    public async Task<ProtectedSecret> ProtectAsync(byte[] plaintext, string purpose, CancellationToken cancellationToken)
    {
        var dataKey = RandomNumberGenerator.GetBytes(KeyBytes);
        try
        {
            var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[TagBytes];
            using (var aes = new AesGcm(dataKey, TagBytes))
            {
                aes.Encrypt(nonce, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes(purpose));
            }

            return new ProtectedSecret(ciphertext, nonce, tag, await keyWrapper.WrapAsync(dataKey, cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new AccessStoreUnavailableException();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    public async Task<byte[]> UnprotectAsync(ProtectedSecret secret, string purpose, CancellationToken cancellationToken)
    {
        byte[]? dataKey = null;
        try
        {
            dataKey = await keyWrapper.UnwrapAsync(secret.WrappedKey, cancellationToken);
            var plaintext = new byte[secret.Ciphertext.Length];
            using var aes = new AesGcm(dataKey, TagBytes);
            aes.Decrypt(secret.Nonce, secret.Ciphertext, secret.Tag, plaintext, Encoding.UTF8.GetBytes(purpose));
            return plaintext;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new AccessStoreUnavailableException();
        }
        finally
        {
            if (dataKey is not null) CryptographicOperations.ZeroMemory(dataKey);
        }
    }
}
```

- [ ] **Step 4: Run to verify pass**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter FullyQualifiedName~EnvelopeSecretProtectorTests`
Expected: 4 PASS.

- [ ] **Step 5: Commit**

```bash
git add backend/src/Clis.Application/Access/ISecretProtector.cs backend/src/Clis.Infrastructure/Access backend/tests/Clis.Integration.Tests/EnvelopeSecretProtectorTests.cs
git commit -m "feat: add AES-GCM envelope protection behind a key-wrapper port"
```

---

### Task 3: Reusable delegated-token rules and body-token validator

**Files:**

- Create: `backend/src/Clis.Api/Security/AccessTokenRules.cs`, `DelegatedTokenValidator.cs`
- Modify: `backend/src/Clis.Api/Security/AccessControlRegistration.cs` (the `OnTokenValidated` block)
- Create (test helper): `backend/tests/Clis.Integration.Tests/SyntheticIdentity.cs`
- Test: `backend/tests/Clis.Integration.Tests/DelegatedTokenValidatorTests.cs`

**Interfaces:**

- Consumes: `AccessSubject` (existing), `AzureAdOptions`, `AccessStoreUnavailableException` (Task 1).
- Produces:
  - `AccessTokenRules.TryGetSubject(ClaimsPrincipal, AzureAdOptions, out AccessSubject) : bool` (internal static).
  - `DelegatedTokenValidator.ValidateAsync(string token, CancellationToken) : Task<ValidatedDelegatedToken?>` and `ValidatedDelegatedToken(AccessSubject Subject, DateTimeOffset ExpiresAt)`.
  - Test helper `SyntheticIdentity` (used by Tasks 3-5): properties `Tenant`, `Api`, `UserClient`, `WorkloadClient`, `Subject`, `Issuer`; methods `UserToken(Action<Dictionary<string, object>>? mutate = null)`, `WorkloadToken(Action<Dictionary<string, object>>? mutate = null)` (Task 4 supplies the role constant), `Configure(IServiceCollection services, bool accessStoreEnabled = true, int permitLimit = 600)`.

- [ ] **Step 1: Write the helper and failing tests**

`SyntheticIdentity` references `AccessStoreOptions` (Task 4), so in this task create it with the workload parts commented out is **not** allowed. Instead create it now **without** `WorkloadToken`/`AccessStoreOptions`, and extend it in Task 4 Step 1.

```csharp
// backend/tests/Clis.Integration.Tests/SyntheticIdentity.cs
using System.Security.Cryptography;
using Clis.Api.Configuration;
using Clis.Api.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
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

    protected internal string Create(Dictionary<string, object> claims, Action<Dictionary<string, object>>? mutate, TimeSpan? lifetime)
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
```

Note: `StaticConfigurationManager<T>` is in `Microsoft.IdentityModel.Protocols`; add `using Microsoft.IdentityModel.Protocols;` as `AccessControlTests.cs` does.

```csharp
// backend/tests/Clis.Integration.Tests/DelegatedTokenValidatorTests.cs
using Clis.Api.Configuration;
using Clis.Api.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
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
        services.AddClisAccessControl();
        identity.ConfigureAzureAd(services);
        services.PostConfigure<AzureAdOptions>(options => options.Enabled = enabled);
        identity.ConfigureJwt(services, JwtBearerDefaults.AuthenticationScheme);
        services.AddSingleton<DelegatedTokenValidator>();
        return services.BuildServiceProvider().GetRequiredService<DelegatedTokenValidator>();
    }
}
```

- [ ] **Step 2: Run to verify it fails**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter FullyQualifiedName~DelegatedTokenValidatorTests`
Expected: build FAIL, `DelegatedTokenValidator` does not exist.

- [ ] **Step 3: Implement the shared rules, validator and refactor**

```csharp
// backend/src/Clis.Api/Security/AccessTokenRules.cs
using System.Security.Claims;
using Clis.Api.Configuration;
using Clis.Application.Access;

namespace Clis.Api.Security;

internal static class AccessTokenRules
{
    public static bool TryGetSubject(ClaimsPrincipal principal, AzureAdOptions identity, out AccessSubject subject)
    {
        subject = default;
        var tenants = principal.FindAll("tid").ToArray();
        var subjects = principal.FindAll("oid").ToArray();
        var callers = principal.FindAll("azp").ToArray();
        if (tenants.Length != 1 || !Guid.TryParse(tenants[0].Value, out var tenant) ||
            tenant != Guid.Parse(identity.TenantId) || subjects.Length != 1 ||
            !Guid.TryParse(subjects[0].Value, out var objectId) || objectId == Guid.Empty ||
            callers.Length != 1 || !Guid.TryParse(callers[0].Value, out var caller) ||
            !identity.AllowedClientIds.Any(clientId => Guid.Parse(clientId) == caller) ||
            principal.FindFirst("ver")?.Value != "2.0")
        {
            return false;
        }

        subject = new AccessSubject(tenant, objectId);
        return true;
    }
}
```

```csharp
// backend/src/Clis.Api/Security/DelegatedTokenValidator.cs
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
            catch (Exception exception) when (exception is not OperationCanceledException)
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
```

In `AccessControlRegistration.cs`, replace the whole `jwt.Events.OnTokenValidated = context => { ... };` block with:

```csharp
jwt.Events.OnTokenValidated = context =>
{
    if (context.Principal is null || !AccessTokenRules.TryGetSubject(context.Principal, identity, out _))
    {
        context.Fail("The access token does not identify an accepted tenant, subject and calling application.");
    }

    return Task.CompletedTask;
};
```

Also add `services.AddSingleton<DelegatedTokenValidator>();` just before `return services;` in `AddClisAccessControl`.

- [ ] **Step 4: Run to verify pass and no regression in the existing 47 access cases**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter "FullyQualifiedName~DelegatedTokenValidatorTests|FullyQualifiedName~AccessControlTests"`
Expected: all PASS (the existing `AccessControlTests` guard the refactor).

- [ ] **Step 5: Commit**

```bash
git add backend/src/Clis.Api/Security backend/tests/Clis.Integration.Tests/SyntheticIdentity.cs backend/tests/Clis.Integration.Tests/DelegatedTokenValidatorTests.cs
git commit -m "feat: validate delegated user tokens from request bodies with shared rules"
```

---

### Task 4: Workload identity scheme, options and policy

**Files:**

- Create: `backend/src/Clis.Api/Configuration/AccessStoreOptions.cs`, `backend/src/Clis.Api/Security/AccessStoreRegistration.cs`
- Modify: `backend/src/Clis.Api/Program.cs` (call `AddClisAccessStore()`), `backend/tests/Clis.Integration.Tests/SyntheticIdentity.cs`
- Test: `backend/tests/Clis.Integration.Tests/AccessStoreWorkloadTests.cs`

**Interfaces:**

- Consumes: `AzureAdOptions`, `SyntheticIdentity` (Task 3).
- Produces:
  - `AccessStoreOptions { Enabled, WorkloadClientIds, PermitLimitPerMinute = 600 }`, `AccessStoreOptions.SectionName = "AccessStore"`, `AccessStoreOptions.RequiredRole = "clis.access.store"`.
  - `AccessStoreRegistration.WorkloadScheme = "BffWorkload"`, `.Policy = "access-store.workload"`, `.RateLimitPolicy = "access-store"`, `AddClisAccessStore(this IServiceCollection)`.
  - `SyntheticIdentity.WorkloadClient`, `.WorkloadToken(...)`, `.Configure(services, accessStoreEnabled, permitLimit)` (helper extension below).

- [ ] **Step 1: Extend the helper and write failing tests**

Add to `SyntheticIdentity`:

```csharp
public Guid WorkloadClient { get; } = Guid.NewGuid();

public string WorkloadToken(Action<Dictionary<string, object>>? mutate = null) =>
    Create(new Dictionary<string, object>
    {
        ["tid"] = Tenant.ToString(),
        ["oid"] = Guid.NewGuid().ToString(),
        ["ver"] = "2.0",
        ["roles"] = new[] { AccessStoreOptions.RequiredRole },
        ["azp"] = WorkloadClient.ToString()
    }, mutate, null);

public void Configure(IServiceCollection services, bool accessStoreEnabled = true, int permitLimit = 600)
{
    ConfigureAzureAd(services);
    services.PostConfigure<AccessStoreOptions>(options =>
    {
        options.Enabled = accessStoreEnabled;
        options.WorkloadClientIds = [WorkloadClient.ToString()];
        options.PermitLimitPerMinute = permitLimit;
    });
    ConfigureJwt(services, JwtBearerDefaults.AuthenticationScheme);
    ConfigureJwt(services, AccessStoreRegistration.WorkloadScheme);
}
```

```csharp
// backend/tests/Clis.Integration.Tests/AccessStoreWorkloadTests.cs
using System.Net;
using System.Net.Http.Headers;
using Clis.Api.Configuration;
using Clis.Api.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Get("/test-user", identity.WorkloadToken()))).StatusCode);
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

    [Fact]
    public async Task The_disabled_default_rejects_even_a_correctly_signed_workload_token()
    {
        await using var factory = CreateFactory(accessStoreEnabled: false);
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Get("/test-workload", identity.WorkloadToken()))).StatusCode);
    }

    [Theory]
    [InlineData("overlap")]
    [InlineData("empty")]
    [InlineData("malformed")]
    [InlineData("authentication-off")]
    public async Task Enabled_access_store_requires_valid_disjoint_workload_ids_and_enabled_authentication(string fault)
    {
        await using var factory = CreateFactory().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.PostConfigure<AccessStoreOptions>(options =>
            {
                switch (fault)
                {
                    case "overlap": options.WorkloadClientIds = [identity.UserClient.ToString()]; break;
                    case "empty": options.WorkloadClientIds = []; break;
                    case "malformed": options.WorkloadClientIds = ["invalid"]; break;
                }
            })).ConfigureTestServices(services =>
            {
                if (fault == "authentication-off") services.PostConfigure<AzureAdOptions>(options => options.Enabled = false);
            }));

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    public void Dispose() => identity.Dispose();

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
```

- [ ] **Step 2: Run to verify it fails**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter FullyQualifiedName~AccessStoreWorkloadTests`
Expected: build FAIL, `AccessStoreOptions`/`AccessStoreRegistration` do not exist.

- [ ] **Step 3: Implement**

```csharp
// backend/src/Clis.Api/Configuration/AccessStoreOptions.cs
namespace Clis.Api.Configuration;

public sealed class AccessStoreOptions
{
    public const string SectionName = "AccessStore";
    public const string RequiredRole = "clis.access.store";

    public bool Enabled { get; set; }
    public string[] WorkloadClientIds { get; set; } = [];
    public int PermitLimitPerMinute { get; set; } = 600;
}
```

```csharp
// backend/src/Clis.Api/Security/AccessStoreRegistration.cs
using System.Security.Claims;
using System.Threading.RateLimiting;
using Clis.Api.Configuration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Clis.Api.Security;

public static class AccessStoreRegistration
{
    public const string WorkloadScheme = "BffWorkload";
    public const string Policy = "access-store.workload";
    public const string RateLimitPolicy = "access-store";

    internal static bool IsWorkload(ClaimsPrincipal user, AzureAdOptions azure, AccessStoreOptions store)
    {
        var tenants = user.FindAll("tid").ToArray();
        var callers = user.FindAll("azp").ToArray();
        return tenants.Length == 1 && Guid.TryParse(tenants[0].Value, out var tenant) &&
            tenant == Guid.Parse(azure.TenantId) &&
            callers.Length == 1 && Guid.TryParse(callers[0].Value, out var caller) &&
            store.WorkloadClientIds.Any(id => Guid.Parse(id) == caller) &&
            user.FindFirst("ver")?.Value == "2.0" &&
            !user.HasClaim(claim => claim.Type == "scp") &&
            user.FindAll("roles").Any(role => role.Value == AccessStoreOptions.RequiredRole);
    }

    public static IServiceCollection AddClisAccessStore(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<AccessStoreOptions>()
            .BindConfiguration(AccessStoreOptions.SectionName)
            .Validate<IOptions<AzureAdOptions>>((options, azure) => !options.Enabled ||
                (azure.Value.Enabled && options.PermitLimitPerMinute > 0 &&
                 options.WorkloadClientIds is { Length: > 0 } &&
                 options.WorkloadClientIds.All(id => Guid.TryParse(id, out var guid) && guid != Guid.Empty) &&
                 !options.WorkloadClientIds.Intersect(azure.Value.AllowedClientIds, StringComparer.OrdinalIgnoreCase).Any()),
                "Enabled access store requires enabled authentication and explicit, valid workload client IDs that are not approved user callers.")
            .ValidateOnStart();

        services.AddAuthentication().AddJwtBearer(WorkloadScheme, _ => { });
        services.AddOptions<JwtBearerOptions>(WorkloadScheme)
            .Configure<IOptions<AzureAdOptions>, IOptions<AccessStoreOptions>>((jwt, azure, store) =>
            {
                var identity = azure.Value;
                jwt.MapInboundClaims = false;
                jwt.IncludeErrorDetails = false;
                jwt.SaveToken = false;
                jwt.RequireHttpsMetadata = true;
                if (!identity.Enabled || !store.Value.Enabled)
                {
                    jwt.Events.OnMessageReceived = context =>
                    {
                        context.NoResult();
                        return Task.CompletedTask;
                    };
                    return;
                }

                jwt.Authority = $"https://login.microsoftonline.com/{identity.TenantId}/v2.0";
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Authority,
                    ValidAudience = identity.Audience,
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    RequireSignedTokens = true,
                    RequireExpirationTime = true,
                    IgnoreTrailingSlashWhenValidatingAudience = false,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256]
                };
                jwt.Events.OnTokenValidated = context =>
                {
                    if (context.Principal is null || !IsWorkload(context.Principal, identity, store.Value))
                    {
                        context.Fail("The access token does not identify the approved access-store workload.");
                    }

                    return Task.CompletedTask;
                };
            });

        services.AddAuthorizationBuilder().AddPolicy(Policy, policy => policy
            .AddAuthenticationSchemes(WorkloadScheme)
            .RequireAuthenticatedUser());

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst("azp")?.Value ?? "anonymous",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = context.RequestServices.GetRequiredService<IOptions<AccessStoreOptions>>().Value.PermitLimitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        });
        return services;
    }
}
```

Add `using Microsoft.Extensions.DependencyInjection.Extensions;` for `TryAddSingleton`. In `Program.cs` add `builder.Services.AddClisAccessStore();` directly after `builder.Services.AddClisAccessControl();`.

- [ ] **Step 4: Run to verify pass**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter "FullyQualifiedName~AccessStoreWorkloadTests|FullyQualifiedName~AccessControlTests"`
Expected: all PASS. If the disjointness case reports no `OptionsValidationException`, confirm `ValidateOnStart` ran by creating the client (it does in these tests).

- [ ] **Step 5: Commit**

```bash
git add backend/src/Clis.Api backend/tests/Clis.Integration.Tests
git commit -m "feat: authenticate the BFF as a distinct access-store workload"
```

---

### Task 5: Internal access-store endpoints and safe default store

**Files:**

- Create: `backend/src/Clis.Api/Endpoints/AccessStoreEndpoints.cs`, `backend/src/Clis.Infrastructure/Access/UnavailableAccessSessionStore.cs`
- Modify: `backend/src/Clis.Infrastructure/DependencyInjection.cs` (register the unavailable store), `backend/src/Clis.Api/Program.cs`
- Test: `backend/tests/Clis.Integration.Tests/RecordingAccessSessionStore.cs`, `AccessStoreHost.cs`, `AccessStoreEndpointTests.cs`

**Interfaces:**

- Consumes: Tasks 1-4 types.
- Produces: routes under `/internal/v1/access`: `POST /transactions` (204/409/400), `POST /transactions/{digest}/claim` (200 `ClaimedSignInTransactionResponse`/409), `POST /transactions/{digest}/complete` (204/409/400), `POST /transactions/{digest}/cancel` (204), `GET /sessions/{digest}` (200 `StoredSessionResponse`/404), `DELETE /sessions/{digest}` (204). Store outage maps to 503. Every route requires `AccessStoreRegistration.Policy` and the rate-limit policy.

- [ ] **Step 1: Write helpers and failing tests**

```csharp
// backend/tests/Clis.Integration.Tests/RecordingAccessSessionStore.cs
using Clis.Application.Access;

namespace Clis.Integration.Tests;

/// <summary>Test double. It is not a runtime identity store and must never leave the test assembly.</summary>
internal sealed class RecordingAccessSessionStore : IAccessSessionStore
{
    public List<string> Calls { get; } = [];
    public SignInCompletion? Completion { get; private set; }
    public bool Unavailable { get; set; }
    public bool CompleteResult { get; set; } = true;
    public StoredSession? Session { get; set; }
    public ClaimedSignInTransaction? Claimed { get; set; }

    private Task Record(string call)
    {
        Calls.Add(call);
        return Unavailable ? throw new AccessStoreUnavailableException() : Task.CompletedTask;
    }

    public async Task<bool> CreateTransactionAsync(NewSignInTransaction transaction, CancellationToken cancellationToken)
    {
        await Record("create");
        return true;
    }

    public async Task<ClaimedSignInTransaction?> ClaimTransactionAsync(string transactionDigest, CancellationToken cancellationToken)
    {
        await Record("claim");
        return Claimed;
    }

    public async Task<bool> CompleteSignInAsync(SignInCompletion completion, CancellationToken cancellationToken)
    {
        await Record("complete");
        Completion = completion;
        return CompleteResult;
    }

    public Task CancelSignInAsync(string transactionDigest, CancellationToken cancellationToken) => Record("cancel");

    public async Task<StoredSession?> GetSessionAsync(string sessionDigest, CancellationToken cancellationToken)
    {
        await Record("get");
        return Session;
    }

    public Task DeleteSessionAsync(string sessionDigest, CancellationToken cancellationToken) => Record("delete");
}
```

```csharp
// backend/tests/Clis.Integration.Tests/AccessStoreHost.cs
using Clis.Application.Access;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Clis.Integration.Tests;

internal sealed class AccessStoreHost : IAsyncDisposable
{
    public SyntheticIdentity Identity { get; } = new();
    public RecordingAccessSessionStore Store { get; } = new();
    public WebApplicationFactory<Program> Factory { get; }

    public AccessStoreHost(bool enabled = true, int permitLimit = 600) =>
        Factory = new BootstrapFactory("Production").WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            Identity.Configure(services, enabled, permitLimit);
            services.RemoveAll<IAccessSessionStore>();
            services.AddSingleton<IAccessSessionStore>(Store);
        }));

    public HttpClient Client(string? token = null)
    {
        var client = Factory.CreateClient();
        if (token is not null) client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        Identity.Dispose();
    }
}
```

```csharp
// backend/tests/Clis.Integration.Tests/AccessStoreEndpointTests.cs
using System.Net;
using System.Net.Http.Json;
using Clis.Application.Access;
using Clis.Contracts.Access;

namespace Clis.Integration.Tests;

public sealed class AccessStoreEndpointTests
{
    private static readonly string Transaction = new('a', 64);
    private static readonly string Session = new('b', 64);
    private static readonly string Previous = new('c', 64);

    [Fact]
    public async Task Anonymous_user_token_and_disabled_default_are_rejected_before_the_store()
    {
        await using var host = new AccessStoreHost();
        using var anonymous = host.Client();
        using var user = host.Client(host.Identity.UserToken());
        var body = new CreateSignInTransactionRequest(Transaction, "s", "n", "v");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/internal/v1/access/transactions", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.PostAsJsonAsync("/internal/v1/access/transactions", body)).StatusCode);

        await using var disabled = new AccessStoreHost(enabled: false);
        using var workload = disabled.Client(disabled.Identity.WorkloadToken());
        Assert.Equal(HttpStatusCode.Unauthorized, (await workload.PostAsJsonAsync("/internal/v1/access/transactions", body)).StatusCode);
        Assert.Empty(host.Store.Calls);
        Assert.Empty(disabled.Store.Calls);
    }

    [Fact]
    public async Task Create_claim_cancel_get_and_delete_use_exact_digests()
    {
        await using var host = new AccessStoreHost();
        using var client = host.Client(host.Identity.WorkloadToken());
        host.Store.Claimed = new ClaimedSignInTransaction("s", "n", "v", DateTimeOffset.FromUnixTimeMilliseconds(1_000), DateTimeOffset.FromUnixTimeMilliseconds(2_000));
        host.Store.Session = new StoredSession(new AccessSubject(host.Identity.Tenant, host.Identity.Subject), "synthetic-token",
            DateTimeOffset.FromUnixTimeMilliseconds(1_000), DateTimeOffset.FromUnixTimeMilliseconds(2_000));

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/internal/v1/access/transactions", new CreateSignInTransactionRequest(Transaction, "s", "n", "v"))).StatusCode);
        var claim = await client.PostAsync($"/internal/v1/access/transactions/{Transaction}/claim", null);
        Assert.Equal(new ClaimedSignInTransactionResponse("s", "n", "v", 1_000, 2_000), await claim.Content.ReadFromJsonAsync<ClaimedSignInTransactionResponse>());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/internal/v1/access/transactions/{Transaction}/cancel", null)).StatusCode);
        var session = await client.GetFromJsonAsync<StoredSessionResponse>($"/internal/v1/access/sessions/{Session}");
        Assert.Equal(new StoredSessionResponse(host.Identity.Tenant.ToString(), host.Identity.Subject.ToString(), "synthetic-token", 1_000, 2_000), session);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/internal/v1/access/sessions/{Session}")).StatusCode);
        Assert.Equal(["create", "claim", "cancel", "get", "delete"], host.Store.Calls);
    }

    [Fact]
    public async Task A_repeated_claim_or_missing_session_gives_generic_results()
    {
        await using var host = new AccessStoreHost();
        using var client = host.Client(host.Identity.WorkloadToken());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/internal/v1/access/transactions/{Transaction}/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/internal/v1/access/sessions/{Session}")).StatusCode);
    }

    [Fact]
    public async Task Completion_derives_the_subject_from_the_validated_user_token_and_caps_the_session_lifetime()
    {
        await using var host = new AccessStoreHost();
        using var client = host.Client(host.Identity.WorkloadToken());
        var token = host.Identity.UserToken(lifetime: TimeSpan.FromHours(1));

        var response = await client.PostAsJsonAsync($"/internal/v1/access/transactions/{Transaction}/complete",
            new CompleteSignInRequest(Transaction, Session, Previous, token));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var completion = Assert.IsType<SignInCompletion>(host.Store.Completion);
        Assert.Equal(new AccessSubject(host.Identity.Tenant, host.Identity.Subject), completion.Subject);
        Assert.Equal((Transaction, Session, Previous, token), (completion.TransactionDigest, completion.SessionDigest, completion.PreviousSessionDigest, completion.AccessToken));
        Assert.InRange(completion.ExpiresAt - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), AccessLifetimes.Session);
    }

    [Fact]
    public async Task Completion_with_an_invalid_user_token_or_a_lost_race_is_a_generic_conflict()
    {
        await using var host = new AccessStoreHost();
        using var client = host.Client(host.Identity.WorkloadToken());
        var invalid = await client.PostAsJsonAsync($"/internal/v1/access/transactions/{Transaction}/complete",
            new CompleteSignInRequest(Transaction, Session, null, host.Identity.UserToken(claims => claims["scp"] = "other")));
        Assert.Equal(HttpStatusCode.Conflict, invalid.StatusCode);
        Assert.Empty(host.Store.Calls);

        host.Store.CompleteResult = false;
        var lost = await client.PostAsJsonAsync($"/internal/v1/access/transactions/{Transaction}/complete",
            new CompleteSignInRequest(Transaction, Session, null, host.Identity.UserToken()));
        Assert.Equal(HttpStatusCode.Conflict, lost.StatusCode);
    }

    [Theory]
    [InlineData("route-digest")]
    [InlineData("route-mismatch")]
    [InlineData("session-equals-transaction")]
    [InlineData("previous-digest")]
    [InlineData("empty-token")]
    [InlineData("oversized-token")]
    public async Task Malformed_completion_requests_are_400_without_store_calls(string fault)
    {
        await using var host = new AccessStoreHost();
        using var client = host.Client(host.Identity.WorkloadToken());
        var route = fault == "route-digest" ? "invalid" : Transaction;
        var request = fault switch
        {
            "route-mismatch" => new CompleteSignInRequest(Session, Previous, null, "t"),
            "session-equals-transaction" => new CompleteSignInRequest(Transaction, Transaction, null, "t"),
            "previous-digest" => new CompleteSignInRequest(Transaction, Session, "bad", "t"),
            "empty-token" => new CompleteSignInRequest(Transaction, Session, null, ""),
            "oversized-token" => new CompleteSignInRequest(Transaction, Session, null, new string('x', 16385)),
            _ => new CompleteSignInRequest(Transaction, Session, null, "t")
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/internal/v1/access/transactions/{route}/complete", request)).StatusCode);
        Assert.Empty(host.Store.Calls);
    }

    [Fact]
    public async Task Store_outage_returns_a_safe_503_without_details_or_tokens()
    {
        await using var host = new AccessStoreHost();
        host.Store.Unavailable = true;
        using var client = host.Client(host.Identity.WorkloadToken());
        var token = host.Identity.UserToken();
        var response = await client.PostAsJsonAsync($"/internal/v1/access/transactions/{Transaction}/complete",
            new CompleteSignInRequest(Transaction, Session, null, token));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain(token, body);
        Assert.DoesNotContain("AccessStoreUnavailable", body);
    }

    [Fact]
    public async Task The_default_unavailable_store_returns_503_even_for_a_valid_workload()
    {
        await using var host = new AccessStoreHost();
        await using var factory = host.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IAccessSessionStore, Clis.Infrastructure.Access.UnavailableAccessSessionStore>()));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", host.Identity.WorkloadToken());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync($"/internal/v1/access/sessions/{Session}")).StatusCode);
    }

    [Fact]
    public async Task Requests_beyond_the_workload_limit_are_throttled()
    {
        await using var host = new AccessStoreHost(permitLimit: 2);
        using var client = host.Client(host.Identity.WorkloadToken());
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++) statuses.Add((await client.GetAsync($"/internal/v1/access/sessions/{Session}")).StatusCode);
        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests], statuses);
    }
}
```

Add `using Microsoft.AspNetCore.TestHost; using Microsoft.Extensions.DependencyInjection;` to the test file for the `ConfigureTestServices`/`AddSingleton` calls.

- [ ] **Step 2: Run to verify it fails**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter FullyQualifiedName~AccessStoreEndpointTests`
Expected: build FAIL (`UnavailableAccessSessionStore`, endpoint mapping missing).

- [ ] **Step 3: Implement**

```csharp
// backend/src/Clis.Infrastructure/Access/UnavailableAccessSessionStore.cs
using Clis.Application.Access;

namespace Clis.Infrastructure.Access;

/// <summary>Default registration. Every operation reports unavailable; nothing can create an authenticated session.</summary>
public sealed class UnavailableAccessSessionStore : IAccessSessionStore
{
    public Task<bool> CreateTransactionAsync(NewSignInTransaction transaction, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
    public Task<ClaimedSignInTransaction?> ClaimTransactionAsync(string transactionDigest, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
    public Task<bool> CompleteSignInAsync(SignInCompletion completion, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
    public Task CancelSignInAsync(string transactionDigest, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
    public Task<StoredSession?> GetSessionAsync(string sessionDigest, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
    public Task DeleteSessionAsync(string sessionDigest, CancellationToken cancellationToken) => throw new AccessStoreUnavailableException();
}
```

In `DependencyInjection.AddClisInfrastructure`, before `return services;` add `services.TryAddScoped<IAccessSessionStore, UnavailableAccessSessionStore>();` (usings: `Clis.Application.Access`, `Clis.Infrastructure.Access`, `Microsoft.Extensions.DependencyInjection.Extensions`).

```csharp
// backend/src/Clis.Api/Endpoints/AccessStoreEndpoints.cs
using Clis.Api.Security;
using Clis.Application.Access;
using Clis.Contracts.Access;

namespace Clis.Api.Endpoints;

public static class AccessStoreEndpoints
{
    private const int MaxFieldLength = 256;
    private const int MaxTokenLength = 16384;

    public static IEndpointRouteBuilder MapAccessStoreEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/internal/v1/access")
            .RequireAuthorization(AccessStoreRegistration.Policy)
            .RequireRateLimiting(AccessStoreRegistration.RateLimitPolicy)
            .AddEndpointFilter<UnavailableFilter>();

        group.MapPost("/transactions", async (CreateSignInTransactionRequest request, IAccessSessionStore store, CancellationToken ct) =>
        {
            if (!AccessDigest.IsValid(request.TransactionDigest) || !Bounded(request.State) || !Bounded(request.Nonce) || !Bounded(request.CodeVerifier))
            {
                return Results.StatusCode(StatusCodes.Status400BadRequest);
            }

            return await store.CreateTransactionAsync(
                new NewSignInTransaction(request.TransactionDigest, request.State, request.Nonce, request.CodeVerifier), ct)
                ? Results.NoContent() : Results.StatusCode(StatusCodes.Status409Conflict);
        });

        group.MapPost("/transactions/{digest}/claim", async (string digest, IAccessSessionStore store, CancellationToken ct) =>
        {
            if (!AccessDigest.IsValid(digest)) return Results.StatusCode(StatusCodes.Status400BadRequest);
            var claimed = await store.ClaimTransactionAsync(digest, ct);
            return claimed is null
                ? Results.StatusCode(StatusCodes.Status409Conflict)
                : Results.Ok(new ClaimedSignInTransactionResponse(claimed.State, claimed.Nonce, claimed.CodeVerifier,
                    claimed.CreatedAt.ToUnixTimeMilliseconds(), claimed.ExpiresAt.ToUnixTimeMilliseconds()));
        });

        group.MapPost("/transactions/{digest}/complete", async (string digest, CompleteSignInRequest request,
            DelegatedTokenValidator validator, IAccessSessionStore store, TimeProvider time, CancellationToken ct) =>
        {
            if (!AccessDigest.IsValid(digest) || digest != request.TransactionDigest || !AccessDigest.IsValid(request.SessionDigest) ||
                request.SessionDigest == digest || (request.PreviousSessionDigest is not null && !AccessDigest.IsValid(request.PreviousSessionDigest)) ||
                string.IsNullOrWhiteSpace(request.AccessToken) || request.AccessToken.Length > MaxTokenLength)
            {
                return Results.StatusCode(StatusCodes.Status400BadRequest);
            }

            var token = await validator.ValidateAsync(request.AccessToken, ct);
            var now = time.GetUtcNow();
            if (token is null)
            {
                return Results.StatusCode(StatusCodes.Status409Conflict);
            }

            var expires = token.ExpiresAt < now + AccessLifetimes.Session ? token.ExpiresAt : now + AccessLifetimes.Session;
            if (expires <= now)
            {
                return Results.StatusCode(StatusCodes.Status409Conflict);
            }

            return await store.CompleteSignInAsync(new SignInCompletion(digest, request.SessionDigest,
                request.PreviousSessionDigest, token.Subject, request.AccessToken, expires), ct)
                ? Results.NoContent() : Results.StatusCode(StatusCodes.Status409Conflict);
        });

        group.MapPost("/transactions/{digest}/cancel", async (string digest, IAccessSessionStore store, CancellationToken ct) =>
        {
            if (!AccessDigest.IsValid(digest)) return Results.StatusCode(StatusCodes.Status400BadRequest);
            await store.CancelSignInAsync(digest, ct);
            return Results.NoContent();
        });

        group.MapGet("/sessions/{digest}", async (string digest, IAccessSessionStore store, CancellationToken ct) =>
        {
            if (!AccessDigest.IsValid(digest)) return Results.StatusCode(StatusCodes.Status400BadRequest);
            var session = await store.GetSessionAsync(digest, ct);
            return session is null
                ? Results.StatusCode(StatusCodes.Status404NotFound)
                : Results.Ok(new StoredSessionResponse(session.Subject.TenantId.ToString(), session.Subject.ObjectId.ToString(),
                    session.AccessToken, session.CreatedAt.ToUnixTimeMilliseconds(), session.ExpiresAt.ToUnixTimeMilliseconds()));
        });

        group.MapDelete("/sessions/{digest}", async (string digest, IAccessSessionStore store, CancellationToken ct) =>
        {
            if (!AccessDigest.IsValid(digest)) return Results.StatusCode(StatusCodes.Status400BadRequest);
            await store.DeleteSessionAsync(digest, ct);
            return Results.NoContent();
        });

        return app;
    }

    private static bool Bounded(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= MaxFieldLength;

    private sealed class UnavailableFilter : IEndpointFilter
    {
        public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
        {
            try
            {
                return await next(context);
            }
            catch (AccessStoreUnavailableException)
            {
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        }
    }
}
```

In `Program.cs`: after `app.UseAuthorization();` add `app.UseRateLimiter();`; before `app.MapFallback(...)` add `app.MapAccessStoreEndpoints();`.

- [ ] **Step 4: Run to verify pass, then the whole Integration suite**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests`
Expected: all PASS (new endpoint tests plus the unchanged bootstrap/access suites). If a 4xx/5xx response has an empty body rather than problem JSON, confirm `UseStatusCodePages` handles it (it does for 401/404 today).

- [ ] **Step 5: Commit**

```bash
git add backend/src/Clis.Api backend/src/Clis.Infrastructure backend/tests/Clis.Integration.Tests
git commit -m "feat: add authenticated internal access-store endpoints with unavailable default"
```

---

### Task 6: BFF `AccessStoreClient`

**Files:**

- Create: `apps/web/src/lib/auth/access-store-client.ts`
- Test: `apps/web/src/lib/auth/access-store-client.test.ts`
- Modify: `apps/web/src/lib/auth/bff.ts` (30-second API/BFF clock-skew tolerance), `apps/web/src/lib/auth/bff.test.ts` (one added test)

**Interfaces:**

- Consumes: `AuthStore`, `ServerSession`, `SignInTransaction` from `bff.ts`; `createApiClient`, `ApiError`, `JsonValue` from `../api/client.ts`.
- Produces: `createAccessStoreClient({ baseUrl, workloadToken, fetch? }): AuthStore`. `workloadToken` is an injected `() => Promise<string>` (the hosting-specific managed-identity adapter is gated and not built here). The client never persists or logs it.

- [ ] **Step 1: Write the failing tests**

```ts
// apps/web/src/lib/auth/access-store-client.test.ts
import assert from 'node:assert/strict';
import test from 'node:test';
import { ApiError } from '../api/client.ts';
import { createAccessStoreClient } from './access-store-client.ts';

const transaction = 'a'.repeat(64);
const session = 'b'.repeat(64);
const previous = 'c'.repeat(64);

interface Seen {
  url: URL;
  method: string;
  headers: Headers;
  body?: string;
  redirect?: string;
  credentials?: string;
}

function harness(respond: (seen: Seen) => Response) {
  const seen: Seen[] = [];
  const fetcher: typeof fetch = async (input, init) => {
    const entry: Seen = {
      url: new URL(String(input)),
      method: init?.method ?? 'GET',
      headers: new Headers(init?.headers),
      body: typeof init?.body === 'string' ? init.body : undefined,
      redirect: init?.redirect,
      credentials: init?.credentials,
    };
    seen.push(entry);
    return respond(entry);
  };
  const client = createAccessStoreClient({
    baseUrl: 'https://api.example.test',
    workloadToken: async () => 'synthetic-workload-token',
    fetch: fetcher,
  });
  return { seen, client };
}

const empty = (status = 204) => new Response(null, { status });
const json = (body: object, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

test('every request is HTTPS, server-authenticated, redirect-free and credential-free', async () => {
  const { seen, client } = harness(() => empty());
  await client.putTransaction(transaction, {
    state: 's',
    nonce: 'n',
    verifier: 'v',
    createdAt: 1,
    expiresAt: 2,
  });
  await client.cancelSignIn(transaction);
  await client.deleteSession(session);

  assert.deepEqual(
    seen.map((entry) => [entry.method, entry.url.pathname]),
    [
      ['POST', '/internal/v1/access/transactions'],
      ['POST', `/internal/v1/access/transactions/${transaction}/cancel`],
      ['DELETE', `/internal/v1/access/sessions/${session}`],
    ],
  );
  for (const entry of seen) {
    assert.equal(entry.headers.get('Authorization'), 'Bearer synthetic-workload-token');
    assert.equal(entry.redirect, 'error');
    assert.equal(entry.credentials, 'omit');
    assert.equal(entry.url.origin, 'https://api.example.test');
  }
  assert.deepEqual(JSON.parse(seen[0].body ?? ''), {
    transactionDigest: transaction,
    state: 's',
    nonce: 'n',
    codeVerifier: 'v',
  });
});

test('claim maps the API response and treats a conflict as no transaction', async () => {
  let conflict = false;
  const { client } = harness(() =>
    conflict
      ? empty(409)
      : json({
          state: 's',
          nonce: 'n',
          codeVerifier: 'v',
          createdAtUnixMilliseconds: 10,
          expiresAtUnixMilliseconds: 20,
        }),
  );
  assert.deepEqual(await client.claimTransaction(transaction), {
    state: 's',
    nonce: 'n',
    verifier: 'v',
    createdAt: 10,
    expiresAt: 20,
  });
  conflict = true;
  assert.equal(await client.claimTransaction(transaction), undefined);
});

test('completion sends only digests and the user token and maps conflict to false', async () => {
  let status = 204;
  const { seen, client } = harness(() => empty(status));
  const value = {
    tenantId: 't',
    objectId: 'o',
    accessToken: 'synthetic-user-token',
    createdAt: 1,
    expiresAt: 2,
  };

  assert.equal(await client.completeSignIn(transaction, session, value, previous), true);
  assert.deepEqual(JSON.parse(seen[0].body ?? ''), {
    transactionDigest: transaction,
    sessionDigest: session,
    previousSessionDigest: previous,
    accessToken: 'synthetic-user-token',
  });
  status = 409;
  assert.equal(await client.completeSignIn(transaction, session, value), false);
  assert.equal(JSON.parse(seen[1].body ?? '').previousSessionDigest, null);
});

test('session reads map the response and 404 means signed out', async () => {
  let found = true;
  const { client } = harness(() =>
    found
      ? json({
          tenantId: 't',
          objectId: 'o',
          accessToken: 'tok',
          createdAtUnixMilliseconds: 1,
          expiresAtUnixMilliseconds: 2,
        })
      : empty(404),
  );
  assert.deepEqual(await client.getSession(session), {
    tenantId: 't',
    objectId: 'o',
    accessToken: 'tok',
    createdAt: 1,
    expiresAt: 2,
  });
  found = false;
  assert.equal(await client.getSession(session), undefined);
});

test('outages, malformed bodies and unexpected statuses are errors, never empty results', async () => {
  for (const response of [
    () => empty(503),
    () => empty(500),
    () => empty(401),
    () => json({ state: 1 }),
    () => new Response('<html>', { status: 200, headers: { 'Content-Type': 'text/html' } }),
  ]) {
    const { client } = harness(response);
    await assert.rejects(client.claimTransaction(transaction), ApiError);
    await assert.rejects(client.getSession(session), ApiError);
  }
});

test('invalid digests never reach the network and insecure bases are refused', async () => {
  const { seen, client } = harness(() => empty());
  await assert.rejects(client.cancelSignIn('../admin'), ApiError);
  await assert.rejects(client.getSession('A'.repeat(64)), ApiError);
  assert.equal(seen.length, 0);
  assert.throws(
    () =>
      createAccessStoreClient({
        baseUrl: 'http://api.example.test',
        workloadToken: async () => 't',
      }),
    ApiError,
  );
});

test('errors never contain either token', async () => {
  const { client } = harness(() => empty(503));
  await assert.rejects(
    client.completeSignIn(transaction, session, {
      tenantId: 't',
      objectId: 'o',
      accessToken: 'synthetic-user-token',
      createdAt: 1,
      expiresAt: 2,
    }),
    (error: Error) => {
      assert.doesNotMatch(error.message, /synthetic-(user|workload)-token/);
      return true;
    },
  );
});

test('a missing or malformed workload token fails before any request', async () => {
  const seen: string[] = [];
  const client = createAccessStoreClient({
    baseUrl: 'https://api.example.test',
    workloadToken: async () => 'bad token',
    fetch: async (input) => {
      seen.push(String(input));
      return empty();
    },
  });
  await assert.rejects(client.deleteSession(session), ApiError);
  assert.equal(seen.length, 0);
});
```

Add to `bff.test.ts` (extending its fixture's `now` handling) a test that a transaction/session whose `createdAt` is up to 30 s ahead of the BFF clock is accepted and 31 s ahead is rejected:

```ts
test('API and BFF clocks may differ by at most thirty seconds', async () => {
  for (const [skew, accepted] of [
    [30000, true],
    [31000, false],
  ] as const) {
    const context = await fixture();
    const start = await context.begin();
    for (const transaction of context.transactions.values()) transaction.createdAt += skew;
    const outcome = context.bff.finishSignIn(start.callback, start.cookie.value);
    if (accepted) await outcome;
    else await assert.rejects(outcome, AuthError);
  }
});
```

- [ ] **Step 2: Run to verify it fails**

Run: `pnpm web:test`
Expected: FAIL: `access-store-client.ts` is missing, and the skew test fails for the 30 s case because `createdAt > now()` is rejected today.

- [ ] **Step 3: Implement**

```ts
// apps/web/src/lib/auth/access-store-client.ts
import 'server-only';
import { ApiError, createApiClient, type JsonValue } from '../api/client.ts';
import type { AuthStore, ServerSession, SignInTransaction } from './bff.ts';

const digestPattern = /^[0-9a-f]{64}$/;
const tokenPattern = /^[A-Za-z0-9._~+/=-]+$/;

export interface AccessStoreClientOptions {
  baseUrl: string;
  workloadToken: () => Promise<string>;
  fetch?: typeof fetch;
}

type Json = Record<string, JsonValue>;

function object(value: JsonValue): Json {
  if (!value || typeof value !== 'object' || Array.isArray(value))
    throw new Error('Unexpected response.');
  return value;
}

function text(value: JsonValue | undefined): string {
  if (typeof value !== 'string' || value.length === 0) throw new Error('Unexpected response.');
  return value;
}

function milliseconds(value: JsonValue | undefined): number {
  if (typeof value !== 'number' || !Number.isSafeInteger(value) || value <= 0)
    throw new Error('Unexpected response.');
  return value;
}

function digest(value: string): string {
  if (!digestPattern.test(value))
    throw new ApiError('configuration', 'The access store key is invalid.');
  return value;
}

export function createAccessStoreClient({
  baseUrl,
  workloadToken,
  fetch: fetcher,
}: AccessStoreClientOptions): AuthStore {
  if (new URL(baseUrl).protocol !== 'https:') {
    throw new ApiError('configuration', 'The access store API must use HTTPS.');
  }
  const api = createApiClient({ baseUrl, fetch: fetcher });

  async function call<Result>(
    method: 'GET' | 'POST' | 'DELETE',
    path: string,
    parse: (value: JsonValue) => Result,
    json?: JsonValue,
  ) {
    const token = await workloadToken();
    if (!token || !tokenPattern.test(token)) {
      throw new ApiError('configuration', 'The workload credential is unavailable.');
    }
    return api.request(`/internal/v1/access${path}`, {
      method,
      headers: { Authorization: `Bearer ${token}` },
      json,
      parse,
    });
  }

  async function unlessStatus<Result>(status: number, action: () => Promise<Result>) {
    try {
      return await action();
    } catch (error) {
      if (error instanceof ApiError && error.kind === 'http' && error.status === status)
        return undefined;
      throw error;
    }
  }

  return {
    async putTransaction(key: string, value: SignInTransaction) {
      await call('POST', '/transactions', () => undefined, {
        transactionDigest: digest(key),
        state: value.state,
        nonce: value.nonce,
        codeVerifier: value.verifier,
      });
    },

    claimTransaction: (key: string) =>
      unlessStatus(409, () =>
        call('POST', `/transactions/${digest(key)}/claim`, (value): SignInTransaction => {
          const body = object(value);
          return {
            state: text(body.state),
            nonce: text(body.nonce),
            verifier: text(body.codeVerifier),
            createdAt: milliseconds(body.createdAtUnixMilliseconds),
            expiresAt: milliseconds(body.expiresAtUnixMilliseconds),
          };
        }),
      ),

    async completeSignIn(transactionKey, sessionKey, session: ServerSession, previousSessionKey) {
      const completed = await unlessStatus(409, async () => {
        await call('POST', `/transactions/${digest(transactionKey)}/complete`, () => undefined, {
          transactionDigest: transactionKey,
          sessionDigest: digest(sessionKey),
          previousSessionDigest:
            previousSessionKey === undefined ? null : digest(previousSessionKey),
          accessToken: session.accessToken,
        });
        return true;
      });
      return completed === true;
    },

    async cancelSignIn(transactionKey: string) {
      await call('POST', `/transactions/${digest(transactionKey)}/cancel`, () => undefined);
    },

    getSession: (key: string) =>
      unlessStatus(404, () =>
        call('GET', `/sessions/${digest(key)}`, (value): ServerSession => {
          const body = object(value);
          return {
            tenantId: text(body.tenantId),
            objectId: text(body.objectId),
            accessToken: text(body.accessToken),
            createdAt: milliseconds(body.createdAtUnixMilliseconds),
            expiresAt: milliseconds(body.expiresAtUnixMilliseconds),
          };
        }),
      ),

    async deleteSession(key: string) {
      await call('DELETE', `/sessions/${digest(key)}`, () => undefined);
    },
  };
}
```

In `bff.ts` add `const clockSkew = 30 * 1000;` beside the other constants and change both future-timestamp checks: `transaction.createdAt > now()` becomes `transaction.createdAt > now() + clockSkew`, and in `sessionStatus` `session.createdAt > now()` becomes `session.createdAt > now() + clockSkew`.

- [ ] **Step 4: Run to verify pass**

Run: `pnpm web:test && pnpm typecheck && pnpm lint`
Expected: all PASS (including the 44 existing web tests).

- [ ] **Step 5: Commit**

```bash
git add apps/web/src/lib/auth
git commit -m "feat: add BFF access-store client with clock-skew tolerance"
```

---

### Gate A: STOP

Do not start Task 7 until the user confirms the SQL Server x64 test host and supplies `CLIS_TEST_SQL_CONNECTION` out-of-band (never commit it). Report Tasks 1-6 evidence and ask. If the answer is not yet available, finish Tasks 1-6 and hand over.

---

### Task 7: SQL schema, migration and `SqlAccessSessionStore` (Gate A)

**Files:**

- Create: `backend/src/Clis.Infrastructure/Persistence/Access/AccessRows.cs`, `AccessConfigurations.cs`, `SqlAccessSessionStore.cs`; `Persistence/ClisDbContextFactory.cs`; generated `Persistence/Migrations/*`
- Modify: `ClisDbContext.cs`, `DependencyInjection.cs`, `Directory.Packages.props`, `Clis.Infrastructure.csproj`, `Clis.Api.csproj`, `.config/dotnet-tools.json` (new local tool manifest)
- Test: `backend/tests/Clis.Integration.Tests/SqlTestDatabase.cs`, `SqlAccessSessionStoreTests.cs`

**Interfaces:**

- Consumes: `IAccessSessionStore`, `ISecretProtector`, `TimeProvider`.
- Produces: `SqlAccessSessionStore(ClisDbContext, ISecretProtector, TimeProvider, ILogger<SqlAccessSessionStore>)`; DI registration when `Persistence:Enabled` and `AccessStore:Enabled` are both true (requires a registered `IKeyWrapper`, otherwise startup throws); tables `access.SignInTransaction` and `access.SessionRecord`; database role `clis_access_app`.
- Row shapes (public, in `Clis.Infrastructure.Persistence.Access`): `SignInTransactionRow { Digest, Status(Pending=0, Claimed=1, Completed=2, Cancelled=3), CreatedAtUtc, ExpiresAtUtc, RetentionExpiresAtUtc, SessionDigest?, Ciphertext?, Nonce?, Tag?, WrappedKey?, KeyVersion? }`; `SessionRecordRow { Digest, TenantId?, ObjectId?, CreatedAtUtc, ExpiresAtUtc, RevokedAtUtc?, Ciphertext?, Nonce?, Tag?, WrappedKey?, KeyVersion? }`.

- [ ] **Step 1: Add tooling (public NuGet only) and the test gate**

1. Add `<PackageVersion Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.13" />` to `Directory.Packages.props`; add `<PackageReference Include="Microsoft.EntityFrameworkCore.Design" PrivateAssets="all" />` to `Clis.Infrastructure.csproj` and `Clis.Api.csproj`.
2. Create the local tool manifest and install `dotnet-ef` 10.0.13 with the wrapper: `node scripts/dotnet.mjs new tool-manifest` then `node scripts/dotnet.mjs tool install dotnet-ef --version 10.0.13`. If the wrapper cannot run tools, report it and stop rather than installing globally.
3. Add the test host helper:

```csharp
// backend/tests/Clis.Integration.Tests/SqlTestDatabase.cs
using Clis.Application.Access;
using Clis.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Clis.Integration.Tests;

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CLIS_SQL_TESTS") != "required")
        {
            Skip = "SQL Server tests are off. Set CLIS_SQL_TESTS=required and CLIS_TEST_SQL_CONNECTION to run them.";
        }
    }
}

internal sealed class SqlTestDatabase : IAsyncDisposable
{
    private readonly string connectionString;

    private SqlTestDatabase(string connectionString) => this.connectionString = connectionString;

    public static async Task<SqlTestDatabase> CreateAsync()
    {
        var baseConnection = Environment.GetEnvironmentVariable("CLIS_TEST_SQL_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
        {
            throw new InvalidOperationException("CLIS_SQL_TESTS=required needs CLIS_TEST_SQL_CONNECTION; no fallback provider is used.");
        }

        var builder = new SqlConnectionStringBuilder(baseConnection) { InitialCatalog = $"clis_access_{Guid.NewGuid():N}" };
        var database = new SqlTestDatabase(builder.ConnectionString);
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();
        return database;
    }

    public ClisDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ClisDbContext>().UseSqlServer(connectionString).Options);

    public async Task<T?> ScalarAsync<T>(string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default : (T)value;
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }
}

internal sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset now = start;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan span) => now += span;
}
```

- [ ] **Step 2: Write the failing SQL tests**

```csharp
// backend/tests/Clis.Integration.Tests/SqlAccessSessionStoreTests.cs
using System.Security.Cryptography;
using System.Text;
using Clis.Application.Access;
using Clis.Infrastructure.Access;
using Clis.Infrastructure.Persistence.Access;
using Microsoft.Extensions.Logging.Abstractions;

namespace Clis.Integration.Tests;

public sealed class SqlAccessSessionStoreTests
{
    private static readonly string TransactionDigest = new('a', 64);
    private static readonly string SessionDigest = new('b', 64);
    private static readonly string SecondSessionDigest = new('c', 64);
    private static readonly AccessSubject Subject = new(Guid.NewGuid(), Guid.NewGuid());
    private const string Token = "synthetic-delegated-access-token";

    [SqlServerFact]
    public async Task Claim_is_granted_exactly_once_across_independent_instances()
    {
        await using var database = await SqlTestDatabase.CreateAsync();
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        await Store(database, time).CreateTransactionAsync(new NewSignInTransaction(TransactionDigest, "state", "nonce", "verifier"), default);

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            Task.Run(() => Store(database, time).ClaimTransactionAsync(TransactionDigest, default))));

        var winner = Assert.Single(results, result => result is not null);
        Assert.Equal(("state", "nonce", "verifier"), (winner!.State, winner.Nonce, winner.CodeVerifier));
    }

    [SqlServerFact]
    public async Task Secrets_are_ciphertext_at_rest_and_removed_on_completion()
    {
        await using var database = await SqlTestDatabase.CreateAsync();
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(database, time);
        await store.CreateTransactionAsync(new NewSignInTransaction(TransactionDigest, "state-value", "nonce-value", "verifier-value"), default);
        var stored = await database.ScalarAsync<byte[]>("SELECT Ciphertext FROM access.SignInTransaction");
        Assert.DoesNotContain("verifier-value", Encoding.UTF8.GetString(stored!));

        await store.ClaimTransactionAsync(TransactionDigest, default);
        Assert.True(await store.CompleteSignInAsync(Completion(time), default));
        Assert.Null(await database.ScalarAsync<byte[]>("SELECT Ciphertext FROM access.SignInTransaction"));
        var sessionCipher = await database.ScalarAsync<byte[]>("SELECT Ciphertext FROM access.SessionRecord");
        Assert.DoesNotContain(Token, Encoding.UTF8.GetString(sessionCipher!));

        var session = await store.GetSessionAsync(SessionDigest, default);
        Assert.Equal((Subject, Token), (session!.Subject, session.AccessToken));
    }

    [SqlServerFact]
    public async Task Completion_requires_a_current_claimed_transaction_and_succeeds_once()
    {
        await using var database = await SqlTestDatabase.CreateAsync();
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(database, time);
        await store.CreateTransactionAsync(new NewSignInTransaction(TransactionDigest, "s", "n", "v"), default);

        Assert.False(await store.CompleteSignInAsync(Completion(time), default)); // not claimed
        await store.ClaimTransactionAsync(TransactionDigest, default);
        Assert.True(await store.CompleteSignInAsync(Completion(time), default));
        Assert.False(await store.CompleteSignInAsync(Completion(time) with { SessionDigest = SecondSessionDigest }, default));
        Assert.Null(await store.GetSessionAsync(SecondSessionDigest, default));
    }

    [SqlServerFact]
    public async Task A_transaction_expiring_during_redemption_cannot_complete()
    {
        await using var database = await SqlTestDatabase.CreateAsync();
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(database, time);
        await store.CreateTransactionAsync(new NewSignInTransaction(TransactionDigest, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(TransactionDigest, default);
        time.Advance(AccessLifetimes.Transaction + TimeSpan.FromSeconds(1));

        Assert.False(await store.CompleteSignInAsync(Completion(time), default));
        Assert.Null(await store.ClaimTransactionAsync(TransactionDigest, default));
    }

    [SqlServerFact]
    public async Task Cancellation_before_completion_blocks_it_and_after_completion_revokes_the_session()
    {
        await using var database = await SqlTestDatabase.CreateAsync();
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(database, time);
        await store.CreateTransactionAsync(new NewSignInTransaction(TransactionDigest, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(TransactionDigest, default);
        await store.CancelSignInAsync(TransactionDigest, default);
        Assert.False(await store.CompleteSignInAsync(Completion(time), default));
        Assert.Null(await store.GetSessionAsync(SessionDigest, default));

        var other = new string('d', 64);
        await store.CreateTransactionAsync(new NewSignInTransaction(other, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(other, default);
        Assert.True(await store.CompleteSignInAsync(Completion(time) with { TransactionDigest = other, SessionDigest = SecondSessionDigest }, default));
        Assert.NotNull(await store.GetSessionAsync(SecondSessionDigest, default));
        await store.CancelSignInAsync(other, default);
        Assert.Null(await store.GetSessionAsync(SecondSessionDigest, default));
        await store.CancelSignInAsync(other, default); // idempotent
        await store.CancelSignInAsync(new string('e', 64), default); // unknown digest reveals nothing
    }

    [SqlServerFact]
    public async Task Simultaneous_completion_and_cancellation_never_leave_a_usable_session()
    {
        await using var database = await SqlTestDatabase.CreateAsync();
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var transaction = Hex(attempt);
            var session = Hex(1000 + attempt);
            await Store(database, time).CreateTransactionAsync(new NewSignInTransaction(transaction, "s", "n", "v"), default);
            await Store(database, time).ClaimTransactionAsync(transaction, default);
            var completion = Completion(time) with { TransactionDigest = transaction, SessionDigest = session };
            await Task.WhenAll(
                Task.Run(() => Store(database, time).CompleteSignInAsync(completion, default)),
                Task.Run(() => Store(database, time).CancelSignInAsync(transaction, default)));
            Assert.Null(await Store(database, time).GetSessionAsync(session, default));
        }
    }

    [SqlServerFact]
    public async Task Reauthentication_revokes_the_previous_session_in_the_same_transaction()
    {
        await using var database = await SqlTestDatabase.CreateAsync();
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(database, time);
        await store.CreateTransactionAsync(new NewSignInTransaction(TransactionDigest, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(TransactionDigest, default);
        await store.CompleteSignInAsync(Completion(time), default);

        var next = new string('d', 64);
        await store.CreateTransactionAsync(new NewSignInTransaction(next, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(next, default);
        Assert.True(await store.CompleteSignInAsync(Completion(time) with
        {
            TransactionDigest = next, SessionDigest = SecondSessionDigest, PreviousSessionDigest = SessionDigest
        }, default));

        Assert.Null(await store.GetSessionAsync(SessionDigest, default));
        Assert.NotNull(await store.GetSessionAsync(SecondSessionDigest, default));
        Assert.Null(await database.ScalarAsync<byte[]>($"SELECT Ciphertext FROM access.SessionRecord WHERE Digest = '{SessionDigest}'"));
    }

    [SqlServerFact]
    public async Task Expired_and_deleted_sessions_read_as_signed_out()
    {
        await using var database = await SqlTestDatabase.CreateAsync();
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = Store(database, time);
        await store.CreateTransactionAsync(new NewSignInTransaction(TransactionDigest, "s", "n", "v"), default);
        await store.ClaimTransactionAsync(TransactionDigest, default);
        await store.CompleteSignInAsync(Completion(time), default);
        time.Advance(AccessLifetimes.Session + TimeSpan.FromSeconds(1));
        Assert.Null(await store.GetSessionAsync(SessionDigest, default));

        var again = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var fresh = Store(database, again);
        var next = new string('d', 64);
        await fresh.CreateTransactionAsync(new NewSignInTransaction(next, "s", "n", "v"), default);
        await fresh.ClaimTransactionAsync(next, default);
        await fresh.CompleteSignInAsync(Completion(again) with { TransactionDigest = next, SessionDigest = SecondSessionDigest }, default);
        await fresh.DeleteSessionAsync(SecondSessionDigest, default);
        Assert.Null(await fresh.GetSessionAsync(SecondSessionDigest, default));
    }

    [SqlServerFact]
    public async Task An_unusable_key_service_reports_unavailable_and_creates_no_session()
    {
        await using var database = await SqlTestDatabase.CreateAsync();
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var healthy = Store(database, time);
        await healthy.CreateTransactionAsync(new NewSignInTransaction(TransactionDigest, "s", "n", "v"), default);
        await healthy.ClaimTransactionAsync(TransactionDigest, default);

        var broken = new SqlAccessSessionStore(database.CreateContext(), new EnvelopeSecretProtector(new FailingKeyWrapper()), time, NullLogger<SqlAccessSessionStore>.Instance);
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => broken.CompleteSignInAsync(Completion(time), default));
        Assert.Null(await healthy.GetSessionAsync(SessionDigest, default));
    }

    private static SignInCompletion Completion(ManualTimeProvider time) =>
        new(TransactionDigest, SessionDigest, null, Subject, Token, time.GetUtcNow() + AccessLifetimes.Session);

    private static string Hex(int value) => value.ToString("x").PadLeft(64, '0');

    private static SqlAccessSessionStore Store(SqlTestDatabase database, TimeProvider time) =>
        new(database.CreateContext(), new EnvelopeSecretProtector(new LocalKeyWrapper()), time, NullLogger<SqlAccessSessionStore>.Instance);

    private sealed class FailingKeyWrapper : IKeyWrapper
    {
        public Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken) => throw new InvalidOperationException("synthetic");
        public Task<byte[]> UnwrapAsync(WrappedKey key, CancellationToken cancellationToken) => throw new InvalidOperationException("synthetic");
    }

    /// <summary>Test-only wrapper holding the key-encryption key in process memory. Never register outside tests.</summary>
    private sealed class LocalKeyWrapper : IKeyWrapper
    {
        private static readonly byte[] Kek = RandomNumberGenerator.GetBytes(32);

        public Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken)
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var cipher = new byte[dataKey.Length];
            var tag = new byte[16];
            using var aes = new AesGcm(Kek, 16);
            aes.Encrypt(nonce, dataKey, cipher, tag);
            return Task.FromResult(new WrappedKey([.. nonce, .. tag, .. cipher], "test-key-v1"));
        }

        public Task<byte[]> UnwrapAsync(WrappedKey key, CancellationToken cancellationToken)
        {
            var plain = new byte[key.Value.Length - 28];
            using var aes = new AesGcm(Kek, 16);
            aes.Decrypt(key.Value[..12], key.Value[28..], key.Value[12..28], plain);
            return Task.FromResult(plain);
        }
    }
}
```

Also add a non-gated test to `InfrastructureConfigurationTests`-style coverage in a new `AccessStorePersistenceConfigurationTests.cs`: (a) `AccessStore:Enabled=true` with `Persistence:Enabled=true` but **no** `IKeyWrapper` registration throws `InvalidOperationException` when the host builds; (b) a connection string with `Encrypt=False` throws; (c) with both flags false the container resolves `IAccessSessionStore` to `UnavailableAccessSessionStore` and never builds a `ClisDbContext`. Use `new ServiceCollection().AddClisInfrastructure(configuration)` with an in-memory `ConfigurationBuilder` and assert via `BuildServiceProvider(validateScopes: true)`.

- [ ] **Step 3: Run to verify they fail**

Run: `CLIS_SQL_TESTS=required CLIS_TEST_SQL_CONNECTION=<user-supplied> node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter "FullyQualifiedName~SqlAccessSessionStoreTests|FullyQualifiedName~AccessStorePersistenceConfigurationTests"`
Expected: build FAIL (rows, store, migration missing). Without `CLIS_SQL_TESTS`, the SQL tests are reported as skipped, **not passed**.

- [ ] **Step 4: Implement the model, store and registration**

```csharp
// backend/src/Clis.Infrastructure/Persistence/Access/AccessRows.cs
namespace Clis.Infrastructure.Persistence.Access;

public enum SignInTransactionStatus : byte { Pending = 0, Claimed = 1, Completed = 2, Cancelled = 3 }

public sealed class SignInTransactionRow
{
    public string Digest { get; set; } = "";
    public SignInTransactionStatus Status { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset RetentionExpiresAtUtc { get; set; }
    public string? SessionDigest { get; set; }
    public byte[]? Ciphertext { get; set; }
    public byte[]? Nonce { get; set; }
    public byte[]? Tag { get; set; }
    public byte[]? WrappedKey { get; set; }
    public string? KeyVersion { get; set; }
}

public sealed class SessionRecordRow
{
    public string Digest { get; set; } = "";
    public Guid? TenantId { get; set; }
    public Guid? ObjectId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public byte[]? Ciphertext { get; set; }
    public byte[]? Nonce { get; set; }
    public byte[]? Tag { get; set; }
    public byte[]? WrappedKey { get; set; }
    public string? KeyVersion { get; set; }
}
```

```csharp
// backend/src/Clis.Infrastructure/Persistence/Access/AccessConfigurations.cs
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Clis.Infrastructure.Persistence.Access;

internal sealed class SignInTransactionConfiguration : IEntityTypeConfiguration<SignInTransactionRow>
{
    public void Configure(EntityTypeBuilder<SignInTransactionRow> builder)
    {
        builder.ToTable("SignInTransaction", "access");
        builder.HasKey(row => row.Digest);
        builder.Property(row => row.Digest).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(row => row.SessionDigest).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(row => row.KeyVersion).HasMaxLength(128);
        builder.HasIndex(row => row.RetentionExpiresAtUtc);
    }
}

internal sealed class SessionRecordConfiguration : IEntityTypeConfiguration<SessionRecordRow>
{
    public void Configure(EntityTypeBuilder<SessionRecordRow> builder)
    {
        builder.ToTable("SessionRecord", "access");
        builder.HasKey(row => row.Digest);
        builder.Property(row => row.Digest).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(row => row.KeyVersion).HasMaxLength(128);
        builder.HasIndex(row => row.ExpiresAtUtc);
    }
}
```

`ClisDbContext`:

```csharp
using Clis.Infrastructure.Persistence.Access;
using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence;

public sealed class ClisDbContext(DbContextOptions<ClisDbContext> options) : DbContext(options)
{
    public DbSet<SignInTransactionRow> SignInTransactions => Set<SignInTransactionRow>();
    public DbSet<SessionRecordRow> SessionRecords => Set<SessionRecordRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ClisDbContext).Assembly);
}
```

```csharp
// backend/src/Clis.Infrastructure/Persistence/ClisDbContextFactory.cs
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Clis.Infrastructure.Persistence;

/// <summary>Design-time only. The placeholder server name is never connected to.</summary>
internal sealed class ClisDbContextFactory : IDesignTimeDbContextFactory<ClisDbContext>
{
    public ClisDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<ClisDbContext>()
        .UseSqlServer("Server=design-time.invalid;Database=design-time;Encrypt=True").Options);
}
```

```csharp
// backend/src/Clis.Infrastructure/Persistence/Access/SqlAccessSessionStore.cs
using System.Text;
using System.Text.Json;
using Clis.Application.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Clis.Infrastructure.Persistence.Access;

public sealed class SqlAccessSessionStore(
    ClisDbContext db, ISecretProtector protector, TimeProvider time, ILogger<SqlAccessSessionStore> logger) : IAccessSessionStore
{
    private sealed record TransactionSecrets(string State, string Nonce, string CodeVerifier);

    private static string TransactionPurpose(string digest) => $"access.transaction|{digest}|v1";
    private static string SessionPurpose(string digest) => $"access.session|{digest}|v1";

    public Task<bool> CreateTransactionAsync(NewSignInTransaction transaction, CancellationToken cancellationToken) =>
        Guard("create", async () =>
        {
            var now = time.GetUtcNow();
            var plaintext = JsonSerializer.SerializeToUtf8Bytes(new TransactionSecrets(transaction.State, transaction.Nonce, transaction.CodeVerifier));
            var secret = await protector.ProtectAsync(plaintext, TransactionPurpose(transaction.Digest), cancellationToken);
            db.SignInTransactions.Add(new SignInTransactionRow
            {
                Digest = transaction.Digest,
                Status = SignInTransactionStatus.Pending,
                CreatedAtUtc = now,
                ExpiresAtUtc = now + AccessLifetimes.Transaction,
                RetentionExpiresAtUtc = now + AccessLifetimes.Transaction,
                Ciphertext = secret.Ciphertext, Nonce = secret.Nonce, Tag = secret.Tag,
                WrappedKey = secret.WrappedKey.Value, KeyVersion = secret.WrappedKey.KeyVersion
            });
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateException) when (await db.SignInTransactions.AsNoTracking().AnyAsync(row => row.Digest == transaction.Digest, cancellationToken))
            {
                return false;
            }
        });

    public Task<ClaimedSignInTransaction?> ClaimTransactionAsync(string transactionDigest, CancellationToken cancellationToken) =>
        Guard("claim", async () =>
        {
            var now = time.GetUtcNow();
            var claimed = await db.SignInTransactions
                .Where(row => row.Digest == transactionDigest && row.Status == SignInTransactionStatus.Pending && row.ExpiresAtUtc > now)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Status, SignInTransactionStatus.Claimed), cancellationToken);
            if (claimed != 1) return null;

            var row = await db.SignInTransactions.AsNoTracking().SingleAsync(item => item.Digest == transactionDigest, cancellationToken);
            if (row.Ciphertext is null || row.Nonce is null || row.Tag is null || row.WrappedKey is null || row.KeyVersion is null) return null;
            var plaintext = await protector.UnprotectAsync(
                new ProtectedSecret(row.Ciphertext, row.Nonce, row.Tag, new WrappedKey(row.WrappedKey, row.KeyVersion)),
                TransactionPurpose(transactionDigest), cancellationToken);
            var secrets = JsonSerializer.Deserialize<TransactionSecrets>(plaintext) ?? throw new AccessStoreUnavailableException();
            return new ClaimedSignInTransaction(secrets.State, secrets.Nonce, secrets.CodeVerifier, row.CreatedAtUtc, row.ExpiresAtUtc);
        });

    public Task<bool> CompleteSignInAsync(SignInCompletion completion, CancellationToken cancellationToken) =>
        Guard("complete", async () =>
        {
            var secret = await protector.ProtectAsync(Encoding.UTF8.GetBytes(completion.AccessToken), SessionPurpose(completion.SessionDigest), cancellationToken);
            var now = time.GetUtcNow();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var completed = await db.SignInTransactions
                .Where(row => row.Digest == completion.TransactionDigest && row.Status == SignInTransactionStatus.Claimed && row.ExpiresAtUtc > now)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(row => row.Status, SignInTransactionStatus.Completed)
                    .SetProperty(row => row.SessionDigest, completion.SessionDigest)
                    .SetProperty(row => row.RetentionExpiresAtUtc, completion.ExpiresAt)
                    .SetProperty(row => row.Ciphertext, (byte[]?)null)
                    .SetProperty(row => row.Nonce, (byte[]?)null)
                    .SetProperty(row => row.Tag, (byte[]?)null)
                    .SetProperty(row => row.WrappedKey, (byte[]?)null)
                    .SetProperty(row => row.KeyVersion, (string?)null), cancellationToken);
            if (completed != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            if (completion.PreviousSessionDigest is not null)
            {
                await RevokeAsync(completion.PreviousSessionDigest, now, cancellationToken);
            }

            db.SessionRecords.Add(new SessionRecordRow
            {
                Digest = completion.SessionDigest,
                TenantId = completion.Subject.TenantId,
                ObjectId = completion.Subject.ObjectId,
                CreatedAtUtc = now,
                ExpiresAtUtc = completion.ExpiresAt,
                Ciphertext = secret.Ciphertext, Nonce = secret.Nonce, Tag = secret.Tag,
                WrappedKey = secret.WrappedKey.Value, KeyVersion = secret.WrappedKey.KeyVersion
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        });

    public Task CancelSignInAsync(string transactionDigest, CancellationToken cancellationToken) =>
        Guard("cancel", async () =>
        {
            var cancelled = await db.SignInTransactions
                .Where(row => row.Digest == transactionDigest &&
                    (row.Status == SignInTransactionStatus.Pending || row.Status == SignInTransactionStatus.Claimed))
                .ExecuteUpdateAsync(set => set
                    .SetProperty(row => row.Status, SignInTransactionStatus.Cancelled)
                    .SetProperty(row => row.Ciphertext, (byte[]?)null)
                    .SetProperty(row => row.Nonce, (byte[]?)null)
                    .SetProperty(row => row.Tag, (byte[]?)null)
                    .SetProperty(row => row.WrappedKey, (byte[]?)null)
                    .SetProperty(row => row.KeyVersion, (string?)null), cancellationToken);
            if (cancelled == 0)
            {
                var sessionDigest = await db.SignInTransactions.AsNoTracking()
                    .Where(row => row.Digest == transactionDigest && row.Status == SignInTransactionStatus.Completed)
                    .Select(row => row.SessionDigest).SingleOrDefaultAsync(cancellationToken);
                if (sessionDigest is not null) await RevokeAsync(sessionDigest, time.GetUtcNow(), cancellationToken);
            }

            return true;
        });

    public Task<StoredSession?> GetSessionAsync(string sessionDigest, CancellationToken cancellationToken) =>
        Guard("get", async () =>
        {
            var now = time.GetUtcNow();
            var row = await db.SessionRecords.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Digest == sessionDigest && item.RevokedAtUtc == null && item.ExpiresAtUtc > now, cancellationToken);
            if (row?.Ciphertext is null || row.Nonce is null || row.Tag is null || row.WrappedKey is null ||
                row.KeyVersion is null || row.TenantId is null || row.ObjectId is null) return null;
            var plaintext = await protector.UnprotectAsync(
                new ProtectedSecret(row.Ciphertext, row.Nonce, row.Tag, new WrappedKey(row.WrappedKey, row.KeyVersion)),
                SessionPurpose(sessionDigest), cancellationToken);
            return new StoredSession(new AccessSubject(row.TenantId.Value, row.ObjectId.Value),
                Encoding.UTF8.GetString(plaintext), row.CreatedAtUtc, row.ExpiresAtUtc);
        });

    public Task DeleteSessionAsync(string sessionDigest, CancellationToken cancellationToken) =>
        Guard("delete", async () =>
        {
            await RevokeAsync(sessionDigest, time.GetUtcNow(), cancellationToken);
            return true;
        });

    private Task<int> RevokeAsync(string sessionDigest, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.SessionRecords.Where(row => row.Digest == sessionDigest && row.RevokedAtUtc == null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(row => row.RevokedAtUtc, now)
                .SetProperty(row => row.TenantId, (Guid?)null)
                .SetProperty(row => row.ObjectId, (Guid?)null)
                .SetProperty(row => row.Ciphertext, (byte[]?)null)
                .SetProperty(row => row.Nonce, (byte[]?)null)
                .SetProperty(row => row.Tag, (byte[]?)null)
                .SetProperty(row => row.WrappedKey, (byte[]?)null)
                .SetProperty(row => row.KeyVersion, (string?)null), cancellationToken);

    private async Task<T> Guard<T>(string operation, Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (AccessStoreUnavailableException)
        {
            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Access store operation {Operation} failed with {ExceptionType}.", operation, exception.GetType().Name);
            throw new AccessStoreUnavailableException();
        }
    }

    private async Task Guard(string operation, Func<Task<bool>> action) => await Guard<bool>(operation, action);
}
```

Note the overload clash: define the `Task`-returning members with `Guard<bool>`; if the compiler cannot disambiguate `Guard("cancel", ...)`, call `Guard<bool>(...)` and convert with `async` wrappers. Fix by making the non-generic helper private-named `GuardVoid`.

DI (in `DependencyInjection.AddClisInfrastructure`, inside the persistence-enabled branch):

```csharp
var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString);
if (connection.Encrypt == Microsoft.Data.SqlClient.SqlConnectionEncryptOption.Optional)
{
    throw new InvalidOperationException("Enabled persistence requires an encrypted SQL connection.");
}

services.AddDbContext<ClisDbContext>(options => options.UseSqlServer(connectionString));
if (configuration.GetValue<bool>("AccessStore:Enabled"))
{
    services.AddScoped<ISecretProtector>(provider => new EnvelopeSecretProtector(
        provider.GetService<IKeyWrapper>() ?? throw new InvalidOperationException(
            "Enabled access store requires a registered key wrapper.")));
    services.RemoveAll<IAccessSessionStore>();
    services.AddScoped<IAccessSessionStore, SqlAccessSessionStore>();
}
```

Because a missing wrapper must fail at startup, not on the first request, add `services.AddOptions<AccessStoreStartupCheck>().Validate<IServiceProvider>(...)` only if the lazy factory above does not satisfy the non-gated test (a); otherwise resolve `IKeyWrapper` eagerly in a small `IHostedService`/`ValidateOnStart` check. The non-gated test in Step 2 decides which is needed: make it pass.

Generate the migration and add the role grant:

```bash
node scripts/dotnet.mjs ef migrations add AccessSessionStore --project backend/src/Clis.Infrastructure --startup-project backend/src/Clis.Api --output-dir Persistence/Migrations
```

Then append to the generated `Up` (hand-added, executed before the table statements are irrelevant; grants apply to the schema):

```csharp
migrationBuilder.Sql("IF DATABASE_PRINCIPAL_ID('clis_access_app') IS NULL CREATE ROLE [clis_access_app];");
migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[access] TO [clis_access_app];");
```

and the reverse in `Down`: `migrationBuilder.Sql("DROP ROLE IF EXISTS [clis_access_app];");` (revoke grants first is implicit when the schema objects drop). Adding the deployed identity to the role is an environment step that needs its own approval; nothing here creates a login or user.

- [ ] **Step 5: Run to verify pass on the approved host**

Run: `CLIS_SQL_TESTS=required CLIS_TEST_SQL_CONNECTION=<user-supplied> node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter "FullyQualifiedName~SqlAccessSessionStoreTests|FullyQualifiedName~AccessStorePersistenceConfigurationTests"`
Expected: all PASS. Then run the **default** suite without the variables: `node scripts/dotnet.mjs test backend/CLIS.sln`. Expected: PASS with the SQL tests reported as skipped. Record both honestly.

- [ ] **Step 6: Commit**

```bash
git add .config backend
git commit -m "feat: add SQL-backed atomic access session store"
```

---

### Gate B: STOP

Do not start Task 8 until the user approves the membership processing purpose, legal basis and a concrete retention schedule for grant events. Tasks 9 and 10 do not depend on Task 8 and may proceed.

---

### Task 8: SQL membership store, grants and append-only events (Gate B)

**Files:**

- Modify: `AccessRows.cs`, `AccessConfigurations.cs`, `ClisDbContext.cs`, `DependencyInjection.cs`, `AccessControlRegistration.cs` (`TryAddScoped`), `Program.cs` (register infrastructure before access control)
- Create: `Persistence/Access/SqlMembershipPermissionStore.cs`, `MembershipGrantService.cs`, generated migration `MembershipGrants`
- Test: `backend/tests/Clis.Integration.Tests/SqlMembershipTests.cs`

**Interfaces:**

- Consumes: `IMembershipPermissionStore`, `AccessSubject`, `LaboratoryScope`, `LaboratoryPermission`.
- Produces: `MembershipGrantService(ClisDbContext, TimeProvider)` with `GrantAsync(GrantMembership command, CancellationToken)` and `RevokeAsync(RevokeMembership command, CancellationToken)`; records `GrantMembership(AccessSubject Subject, LaboratoryScope Scope, LaboratoryPermission Permission, DateTimeOffset? ValidUntil, AccessSubject Actor, string Reason, string CorrelationId)` and `RevokeMembership(AccessSubject Subject, LaboratoryScope Scope, LaboratoryPermission Permission, AccessSubject Actor, string Reason, string CorrelationId)`. There is no HTTP endpoint and no operator front-end (the spec requires an explicit, audited operator process; its UI/CLI is a separate, separately approved design).
- Tables: `access.MembershipGrant` (current state) and `access.MembershipGrantEvent` (append-only).

- [ ] **Step 1: Write the failing tests (SQL host required)**

Cover, each in its own `[SqlServerFact]` using `SqlTestDatabase`:

1. `HasPermissionAsync` is true only for an active, unexpired grant matching `(tenant, object, organisation, laboratory, permission)` exactly.
2. Denied for unknown subject, other tenant, other organisation, other laboratory, revoked grant, expired `ValidUntil`, and for a store outage (a context pointed at a dropped database throws `AccessStoreUnavailableException`, which the handler must treat as denial; see Step 3 note).
3. `GrantAsync` writes the current row and one `Granted` event in one transaction; a forced failure of the event insert (simulate with a `Reason` longer than 256 characters violating the column limit) leaves **no** grant row.
4. `RevokeAsync` sets `RevokedAtUtc`, appends a `Revoked` event with actor, reason and correlation id, and a second grant for the same key afterwards succeeds (filtered unique index on active grants only).
5. A duplicate active grant is rejected without a second event.
6. Role test: create `CREATE USER [probe_app] WITHOUT LOGIN; ALTER ROLE [clis_access_app] ADD MEMBER [probe_app];`, then `EXECUTE AS USER = 'probe_app'`: `INSERT` into `access.MembershipGrantEvent` succeeds, `UPDATE` and `DELETE` fail with SQL error 229. Use `database.ExecuteAsync` in try/finally with `REVERT`, and assert the `SqlException.Number`.

Example for test 1 (write the others analogously, each with concrete assertions):

```csharp
[SqlServerFact]
public async Task Only_an_exact_active_grant_authorises_the_permission()
{
    await using var database = await SqlTestDatabase.CreateAsync();
    var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
    var subject = new AccessSubject(Guid.NewGuid(), Guid.NewGuid());
    var scope = new LaboratoryScope(Guid.NewGuid(), Guid.NewGuid());
    var actor = new AccessSubject(subject.TenantId, Guid.NewGuid());
    await new MembershipGrantService(database.CreateContext(), time).GrantAsync(
        new GrantMembership(subject, scope, LaboratoryPermission.Read, null, actor, "synthetic-approval-1", "test"), default);
    var store = new SqlMembershipPermissionStore(database.CreateContext(), time);

    Assert.True(await store.HasPermissionAsync(subject, scope, LaboratoryPermission.Read, default));
    Assert.False(await store.HasPermissionAsync(subject with { ObjectId = Guid.NewGuid() }, scope, LaboratoryPermission.Read, default));
    Assert.False(await store.HasPermissionAsync(subject with { TenantId = Guid.NewGuid() }, scope, LaboratoryPermission.Read, default));
    Assert.False(await store.HasPermissionAsync(subject, scope with { OrganisationId = Guid.NewGuid() }, LaboratoryPermission.Read, default));
    Assert.False(await store.HasPermissionAsync(subject, scope with { LaboratoryId = Guid.NewGuid() }, LaboratoryPermission.Read, default));
}
```

- [ ] **Step 2: Run to verify it fails**

Run: `CLIS_SQL_TESTS=required CLIS_TEST_SQL_CONNECTION=<user-supplied> node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter FullyQualifiedName~SqlMembershipTests`
Expected: build FAIL (types missing).

- [ ] **Step 3: Implement**

Rows (add to `AccessRows.cs`):

```csharp
public enum MembershipEventAction : byte { Granted = 0, Revoked = 1 }

public sealed class MembershipGrantRow
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ObjectId { get; set; }
    public Guid OrganisationId { get; set; }
    public Guid LaboratoryId { get; set; }
    public int Permission { get; set; }
    public DateTimeOffset ValidFromUtc { get; set; }
    public DateTimeOffset? ValidUntilUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
}

public sealed class MembershipGrantEventRow
{
    public Guid Id { get; set; }
    public Guid GrantId { get; set; }
    public MembershipEventAction Action { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
    public Guid TenantId { get; set; }
    public Guid ObjectId { get; set; }
    public Guid OrganisationId { get; set; }
    public Guid LaboratoryId { get; set; }
    public int Permission { get; set; }
    public Guid ActorTenantId { get; set; }
    public Guid ActorObjectId { get; set; }
    public string Reason { get; set; } = "";
    public string CorrelationId { get; set; } = "";
}
```

Configurations: table names `MembershipGrant`/`MembershipGrantEvent` in schema `access`; `Reason` `HasMaxLength(256)`, `CorrelationId` `HasMaxLength(128)`; a **filtered unique index** on `MembershipGrant (TenantId, ObjectId, OrganisationId, LaboratoryId, Permission)` with `.HasFilter("[RevokedAtUtc] IS NULL")`; index on `MembershipGrantEvent (GrantId, OccurredAtUtc)`. Add the two `DbSet`s to `ClisDbContext`.

```csharp
// backend/src/Clis.Infrastructure/Persistence/Access/SqlMembershipPermissionStore.cs
using Clis.Application.Access;
using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence.Access;

public sealed class SqlMembershipPermissionStore(ClisDbContext db, TimeProvider time) : IMembershipPermissionStore
{
    public async Task<bool> HasPermissionAsync(AccessSubject subject, LaboratoryScope scope,
        LaboratoryPermission permission, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        try
        {
            return await db.MembershipGrants.AsNoTracking().AnyAsync(grant =>
                grant.TenantId == subject.TenantId && grant.ObjectId == subject.ObjectId &&
                grant.OrganisationId == scope.OrganisationId && grant.LaboratoryId == scope.LaboratoryId &&
                grant.Permission == (int)permission && grant.RevokedAtUtc == null &&
                grant.ValidFromUtc <= now && (grant.ValidUntilUtc == null || grant.ValidUntilUtc > now), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new AccessStoreUnavailableException();
        }
    }
}
```

`LaboratoryPermissionHandler` currently lets store exceptions propagate (the existing `FailingMembershipStore` test expects a 500 with no leaked details). Keep that behaviour: an outage must not grant, and the global handler already hides details. The spec's "membership store failure returns denial" is satisfied because no `Succeed` is called, but make it explicit in the handler by catching only `AccessStoreUnavailableException`:

```csharp
try
{
    if (await memberships.HasPermissionAsync(/* existing arguments */)) context.Succeed(requirement);
}
catch (AccessStoreUnavailableException)
{
    // Outage denies; the requirement stays unmet.
}
```

Other exception types still surface as 500, which the existing log-privacy test covers.

```csharp
// backend/src/Clis.Infrastructure/Persistence/Access/MembershipGrantService.cs
using Clis.Application.Access;
using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence.Access;

public sealed record GrantMembership(AccessSubject Subject, LaboratoryScope Scope, LaboratoryPermission Permission,
    DateTimeOffset? ValidUntil, AccessSubject Actor, string Reason, string CorrelationId);

public sealed record RevokeMembership(AccessSubject Subject, LaboratoryScope Scope, LaboratoryPermission Permission,
    AccessSubject Actor, string Reason, string CorrelationId);

public sealed class MembershipGrantService(ClisDbContext db, TimeProvider time)
{
    public async Task GrantAsync(GrantMembership command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var grant = new MembershipGrantRow
        {
            Id = Guid.NewGuid(), TenantId = command.Subject.TenantId, ObjectId = command.Subject.ObjectId,
            OrganisationId = command.Scope.OrganisationId, LaboratoryId = command.Scope.LaboratoryId,
            Permission = (int)command.Permission, ValidFromUtc = now, ValidUntilUtc = command.ValidUntil
        };
        db.MembershipGrants.Add(grant);
        db.MembershipGrantEvents.Add(Event(grant, MembershipEventAction.Granted, command.Actor, command.Reason, command.CorrelationId, now));
        await db.SaveChangesAsync(cancellationToken); // one SaveChanges = one transaction
    }

    public async Task<bool> RevokeAsync(RevokeMembership command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var grant = await db.MembershipGrants.SingleOrDefaultAsync(row =>
            row.TenantId == command.Subject.TenantId && row.ObjectId == command.Subject.ObjectId &&
            row.OrganisationId == command.Scope.OrganisationId && row.LaboratoryId == command.Scope.LaboratoryId &&
            row.Permission == (int)command.Permission && row.RevokedAtUtc == null, cancellationToken);
        if (grant is null) return false;

        grant.RevokedAtUtc = now;
        db.MembershipGrantEvents.Add(Event(grant, MembershipEventAction.Revoked, command.Actor, command.Reason, command.CorrelationId, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static MembershipGrantEventRow Event(MembershipGrantRow grant, MembershipEventAction action,
        AccessSubject actor, string reason, string correlationId, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), GrantId = grant.Id, Action = action, OccurredAtUtc = now,
        TenantId = grant.TenantId, ObjectId = grant.ObjectId, OrganisationId = grant.OrganisationId,
        LaboratoryId = grant.LaboratoryId, Permission = grant.Permission,
        ActorTenantId = actor.TenantId, ActorObjectId = actor.ObjectId, Reason = reason, CorrelationId = correlationId
    };
}
```

Registration: in the persistence-enabled + `AccessStore:Enabled` branch of `DependencyInjection` add `services.RemoveAll<IMembershipPermissionStore>(); services.AddScoped<IMembershipPermissionStore, SqlMembershipPermissionStore>(); services.AddScoped<MembershipGrantService>();`. To make this independent of registration order, change `AccessControlRegistration` to `services.TryAddScoped<IMembershipPermissionStore, UnavailableMembershipStore>();` (nested class becomes `internal`-visible as it already is) and in `Program.cs` call `AddClisInfrastructure` **before** `AddClisAccessControl`. The existing tests call `RemoveAll<IMembershipPermissionStore>` then add singletons, which remains valid.

Generate and extend the migration:

```bash
node scripts/dotnet.mjs ef migrations add MembershipGrants --project backend/src/Clis.Infrastructure --startup-project backend/src/Clis.Api --output-dir Persistence/Migrations
```

Append to its `Up`: `migrationBuilder.Sql("DENY UPDATE, DELETE ON [access].[MembershipGrantEvent] TO [clis_access_app];");` and the matching `REVOKE` in `Down`. Do not add a retention deletion path for events: no schedule is approved. State this in Task 10's docs.

- [ ] **Step 4: Run to verify pass**

Run: `CLIS_SQL_TESTS=required CLIS_TEST_SQL_CONNECTION=<user-supplied> node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter "FullyQualifiedName~SqlMembershipTests|FullyQualifiedName~AccessControlTests"`
Expected: PASS. Then the default suite without variables must still pass with the SQL tests skipped.

- [ ] **Step 5: Commit**

```bash
git add backend
git commit -m "feat: add SQL membership grants with append-only audit events"
```

---

### Task 9: Expired-row cleanup (needs Task 7)

**Files:**

- Create: `backend/src/Clis.Infrastructure/Persistence/Access/AccessCleanup.cs`, `backend/src/Clis.Worker/AccessCleanupService.cs`
- Modify: `backend/src/Clis.Worker/Program.cs`, `backend/src/Clis.Worker/Configuration/MessagingOptions.cs` (no change; add `AccessCleanupOptions.cs` instead)
- Test: `backend/tests/Clis.Integration.Tests/AccessCleanupTests.cs` (SQL, gated) and one non-gated Worker test added to `WorkerLifecycleTests.cs`

**Interfaces:**

- Produces: `AccessCleanup.RunAsync(ClisDbContext, DateTimeOffset now, int batchSize, CancellationToken) : Task<int>` deleting rows whose `RetentionExpiresAtUtc <= now` (transactions) or `ExpiresAtUtc <= now` (sessions) in bounded batches; `AccessCleanupService : BackgroundService`, registered only when `Persistence:Enabled` and `AccessStore:Enabled` are both true; options `AccessCleanup:IntervalSeconds` (default 60, minimum 5) and `AccessCleanup:BatchSize` (default 500, range 1-5000).

- [ ] **Step 1: Write the failing tests**

Non-gated (add to `WorkerLifecycleTests.cs`, using its existing host-building pattern): with defaults, the Worker's service collection contains **no** `AccessCleanupService` registration and starts/stops cleanly.

Gated SQL tests:

```csharp
[SqlServerFact]
public async Task Cleanup_removes_only_rows_past_their_retention_in_bounded_batches()
{
    await using var database = await SqlTestDatabase.CreateAsync();
    var now = DateTimeOffset.UtcNow;
    await using (var seed = database.CreateContext())
    {
        for (var i = 0; i < 5; i++)
        {
            seed.SignInTransactions.Add(new SignInTransactionRow { Digest = i.ToString("x").PadLeft(64, '0'), Status = SignInTransactionStatus.Pending,
                CreatedAtUtc = now.AddMinutes(-10), ExpiresAtUtc = now.AddMinutes(-5), RetentionExpiresAtUtc = now.AddMinutes(-5) });
        }
        seed.SignInTransactions.Add(new SignInTransactionRow { Digest = new string('f', 64), Status = SignInTransactionStatus.Pending,
            CreatedAtUtc = now, ExpiresAtUtc = now.AddMinutes(5), RetentionExpiresAtUtc = now.AddMinutes(5) });
        seed.SessionRecords.Add(new SessionRecordRow { Digest = new string('e', 64), CreatedAtUtc = now.AddMinutes(-20), ExpiresAtUtc = now.AddMinutes(-1) });
        seed.SessionRecords.Add(new SessionRecordRow { Digest = new string('d', 64), CreatedAtUtc = now, ExpiresAtUtc = now.AddMinutes(10) });
        await seed.SaveChangesAsync();
    }

    await using var context = database.CreateContext();
    Assert.Equal(2, await AccessCleanup.RunAsync(context, now, batchSize: 2, default));
    Assert.Equal(4, await AccessCleanup.RunAsync(context, now, batchSize: 10, default)); // remaining 3 transactions + 1 session? no: see below
}
```

Define the expectation precisely before writing the final assertion: with 5 expired transactions, 1 expired session, batch size 2, the first run deletes at most 2 transactions and 1 session per category, so assert the **sum across repeated runs until zero** equals 6 and that the two unexpired rows remain (`SELECT COUNT(*)` equals 2). Write the test as a loop (`do { total += n } while (n > 0)`) rather than fixed per-run counts, so batching behaviour stays implementation freedom.

- [ ] **Step 2: Run to verify it fails**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter FullyQualifiedName~WorkerLifecycleTests`
Expected: FAIL/build FAIL until `AccessCleanup*` exists.

- [ ] **Step 3: Implement**

```csharp
// backend/src/Clis.Infrastructure/Persistence/Access/AccessCleanup.cs
using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence.Access;

public static class AccessCleanup
{
    /// <summary>Deletes expired rows in bounded batches and returns the number removed.</summary>
    public static async Task<int> RunAsync(ClisDbContext db, DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        var transactionDigests = await db.SignInTransactions.Where(row => row.RetentionExpiresAtUtc <= now)
            .OrderBy(row => row.RetentionExpiresAtUtc).Select(row => row.Digest).Take(batchSize).ToListAsync(cancellationToken);
        var removed = await db.SignInTransactions.Where(row => transactionDigests.Contains(row.Digest)).ExecuteDeleteAsync(cancellationToken);

        var sessionDigests = await db.SessionRecords.Where(row => row.ExpiresAtUtc <= now)
            .OrderBy(row => row.ExpiresAtUtc).Select(row => row.Digest).Take(batchSize).ToListAsync(cancellationToken);
        return removed + await db.SessionRecords.Where(row => sessionDigests.Contains(row.Digest)).ExecuteDeleteAsync(cancellationToken);
    }
}
```

```csharp
// backend/src/Clis.Worker/AccessCleanupService.cs
using Clis.Infrastructure.Persistence;
using Clis.Infrastructure.Persistence.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Clis.Worker;

public sealed class AccessCleanupOptions
{
    public const string SectionName = "AccessCleanup";
    public int IntervalSeconds { get; set; } = 60;
    public int BatchSize { get; set; } = 500;
}

public sealed class AccessCleanupService(IServiceScopeFactory scopes, TimeProvider time,
    IOptions<AccessCleanupOptions> options, ILogger<AccessCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, settings.IntervalSeconds)), time);
        try
        {
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var removed = await AccessCleanup.RunAsync(scope.ServiceProvider.GetRequiredService<ClisDbContext>(),
                        time.GetUtcNow(), Math.Clamp(settings.BatchSize, 1, 5000), stoppingToken);
                    if (removed > 0) logger.LogInformation("Access cleanup removed {Count} expired rows.", removed);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogWarning("Access cleanup failed with {ExceptionType}.", exception.GetType().Name);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }
}
```

In `Worker/Program.cs`, after `AddClisInfrastructure`:

```csharp
builder.Services.Configure<AccessCleanupOptions>(builder.Configuration.GetSection(AccessCleanupOptions.SectionName));
if (builder.Configuration.GetValue<bool>("Persistence:Enabled") && builder.Configuration.GetValue<bool>("AccessStore:Enabled"))
{
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddHostedService<AccessCleanupService>();
}
```

- [ ] **Step 4: Run to verify pass**

Run: `node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter FullyQualifiedName~WorkerLifecycleTests` (non-gated) and, on the approved host, `CLIS_SQL_TESTS=required CLIS_TEST_SQL_CONNECTION=<user-supplied> node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter FullyQualifiedName~AccessCleanupTests`
Expected: PASS; SQL cleanup run reported separately from the default run.

- [ ] **Step 5: Commit**

```bash
git add backend
git commit -m "feat: add bounded cleanup for expired access rows"
```

---

### Task 10: Documentation, evidence and full verification

**Files:**

- Modify: `docs/architecture/decisions/ADR-0007-identity-and-tenancy.md`, `docs/superpowers/specs/2026-10-19-api-owned-access-store-design.md` (status line only), `docs/testing/strategy.md`, `docs/development/getting-started.md`, `docs/development/bootstrap-validation.md`, `docs/superpowers/plans/2026-10-18-first-result.md`
- Do not modify `CLIS-Product-and-Requirements.md` or `AGENTS.md`.

- [ ] **Step 1: Update the documents from executed evidence only**

Re-read each file first (the user edits them). Then:

1. Spec: change `**Status:**` to `Approved by the user on 19 October 2026 for implementation planning; implementation is separately authorised.` and nothing else.
2. ADR-0007: add a section "API-Owned Access Store" recording the accepted decision (API owns durable state; BFF uses `AccessStoreClient`), the workload scheme/role/approved-caller rule, dual-identity completion, the transaction state machine and outcomes, envelope encryption behind `IKeyWrapper` with no production wrapper, membership events and the role-based append-only guarantee, cleanup, and the unchanged disabled defaults. List the remaining gates verbatim from this plan's "Not covered" list. State which tasks actually ran; if Gate A or B was not reached, say the corresponding parts are unimplemented.
3. Testing strategy: add the new suites with their real counts, and the SQL gate: `CLIS_SQL_TESTS=required` plus `CLIS_TEST_SQL_CONNECTION`; SQL tests are skipped (not passed) when off, and fail when required but unconfigured.
4. Getting started: document the two environment variables, that the connection must be a dedicated synthetic-only instance whose login can `CREATE DATABASE`, never to be committed, and the explicit migration command (`ef database update` against an explicitly supplied connection; no startup migrations).
5. Bootstrap validation: add a dated evidence section listing exact commands and results, with "not run" for anything unrun.
6. First Result plan: tick nothing new in Task 1 unless a live gate was met; add one line recording the local API-owned store progress and the remaining gates.

- [ ] **Step 2: Format and check links**

Run: `pnpm exec prettier --write <the changed docs> && pnpm format:check`
Expected: PASS. Confirm every new relative link target exists.

- [ ] **Step 3: Full local verification**

Run, in order, with Node 24 and telemetry opt-outs set:

```bash
pnpm install --frozen-lockfile
pnpm backend:restore --locked-mode
pnpm check
pnpm web:smoke
node scripts/dotnet.mjs build backend/CLIS.sln --configuration Release --no-restore
node scripts/dotnet.mjs test backend/CLIS.sln --configuration Release --no-build
```

Expected: PASS, with SQL tests skipped unless run on the approved host. Then, only if Gate A is met: rerun the gated suites and record the result separately. Check `get_errors` and `git diff --check`; confirm the PRD is unchanged with `git diff --exit-code -- CLIS-Product-and-Requirements.md`.

- [ ] **Step 4: Security review (read-only reviewer permitted)**

Give the reviewer the exact uncommitted/branch scope, the synthetic-only and no-cloud constraints, and the explicit list of deferred gates. Required focus: workload/user token separation, completion race outcomes, digest-only API surface, encryption AAD binding, logging of tokens, rate limiting, and that no default path can mint a session. Fix findings with a reproducing test first, then rerun the affected suites.

- [ ] **Step 5: Commit**

```bash
git add docs
git commit -m "docs: record API-owned access store decision and evidence"
```

---

## Self-Review Against The Spec

- **Decision/architecture, BFF stays OIDC owner, API owns SQL:** Tasks 5-7. No SQL driver enters `apps/web` (Task 6 adds only `fetch` client code).
- **Dual identity per operation:** Task 4 (workload scheme, role, approved azp, disjoint from user callers), Task 3 (body user token validated with identical rules), Task 5 (per-operation requirements and tests).
- **BFF-generated session handle, digest only, cookie after commit:** the existing engine generates and digests the handle and sets the cookie after `completeSignIn` returns; Task 5 tests prove the API never returns a handle; Task 6 sends digests only.
- **Transaction lifecycle, races, idempotent cancel, lost responses:** Task 7 tests (exactly-once claim, completion vs cancellation in both orders and simultaneously, expiry during redemption, delayed revocation). The BFF failure paths (cancel before cookie clearing, 503 retention) already exist and are unchanged.
- **Encryption of tokens and transaction secrets with AAD, no production key wrapper:** Task 2 and Task 7 (startup fails without `IKeyWrapper`).
- **Retention and cleanup:** Task 7 columns, Task 9 service; membership-event retention is explicitly **not** implemented until a schedule is approved (Gate B, documented in Task 10).
- **Membership current-state checks and append-only events:** Task 8 (grants, events, role denial test, outage denies).
- **Fail-closed defaults and startup versus runtime failure:** Tasks 4, 5, 7 (disabled workload scheme returns 401; default store returns 503; misconfiguration fails startup).
- **Rate limits and safe diagnostics:** Task 5 (429 test, 503 without details, no tokens in bodies).
- **Approval boundaries:** the Approval Gates section and Gate A/B stops.
- **Known deliberate limits:** the hosting-specific workload-token acquisition adapter, key-management provider, BFF runtime wiring, operator front-end, Entra changes, HTTPS callback, live verification.
- **Type consistency:** `AccessDigest`, `IAccessSessionStore` members (`CreateTransactionAsync`, `ClaimTransactionAsync`, `CompleteSignInAsync`, `CancelSignInAsync`, `GetSessionAsync`, `DeleteSessionAsync`), `SignInCompletion`, `StoredSession`, `ProtectedSecret`/`WrappedKey`, and `AccessStoreRegistration.Policy/WorkloadScheme/RateLimitPolicy` are used with identical names and signatures in every task that references them.

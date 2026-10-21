using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Azure.Identity;
using Azure.Security.KeyVault.Keys.Cryptography;
using Clis.Application.Access;

namespace Clis.Infrastructure.Access;

/// <summary>
/// Wraps AES-256 data keys remotely. Stored versions may select an older version of the same
/// configured vault/key, but never another endpoint or key. Does not export private keys.
/// </summary>
public sealed partial class KeyVaultKeyWrapper : IKeyWrapper
{
    private readonly Uri keyId;
    private readonly Func<Uri, CryptographyClient> createClient;

    public KeyVaultKeyWrapper(Uri keyId, string? userAssignedClientId = null) : this(keyId, ManagedIdentityClientFactory(userAssignedClientId)) { }

    private static Func<Uri, CryptographyClient> ManagedIdentityClientFactory(string? userAssignedClientId)
    {
        // Managed identity only: no developer, CLI or interactive fallback.
        var identity = string.IsNullOrEmpty(userAssignedClientId)
            ? ManagedIdentityId.SystemAssigned
            : ManagedIdentityId.FromUserAssignedClientId(userAssignedClientId);
        var credential = new ManagedIdentityCredential(new ManagedIdentityCredentialOptions(identity)
        {
            Diagnostics = { IsLoggingEnabled = false, IsLoggingContentEnabled = false, IsDistributedTracingEnabled = false }
        });
        return id => new CryptographyClient(id, credential, new CryptographyClientOptions
        {
            Diagnostics = { IsLoggingContentEnabled = false, IsLoggingEnabled = false, IsDistributedTracingEnabled = false }
        });
    }

    internal KeyVaultKeyWrapper(Uri keyId, Func<Uri, CryptographyClient> createClient)
    {
        if (!IsValidKeyId(keyId?.OriginalString))
        {
            throw new ArgumentException("A versioned Azure public-cloud Key Vault key URI is required.");
        }

        this.keyId = keyId!;
        this.createClient = createClient;
    }

    // Azure public cloud is also used for EU regions. A hostname alone cannot attest residency.
    // The existing SQL KeyVersion column is limited to 128 characters. No schema expansion is needed.
    public static bool IsValidKeyId(string? value) =>
        value is { Length: <= 128 } && VersionedKeyId().IsMatch(value) &&
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.IsDefaultPort;

    [GeneratedRegex(@"\Ahttps://(?![^.]*--)[a-z][a-z0-9-]{1,22}[a-z0-9]\.vault\.azure\.net/keys/[A-Za-z0-9-]{1,127}/[a-f0-9]{32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionedKeyId();

    public async Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (dataKey is not { Length: 32 }) throw new CryptographicException();

            var result = await createClient(keyId).WrapKeyAsync(KeyWrapAlgorithm.RsaOaep256, dataKey, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (result.Algorithm != KeyWrapAlgorithm.RsaOaep256 ||
                result.KeyId != keyId.AbsoluteUri || !IsValidWrappedLength(result.EncryptedKey))
            {
                throw new CryptographicException();
            }

            return new WrappedKey(result.EncryptedKey, keyId.AbsoluteUri);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { throw new AccessStoreUnavailableException(); }
    }

    public async Task<byte[]> UnwrapAsync(WrappedKey key, CancellationToken cancellationToken)
    {
        byte[]? plaintext = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (key is null || !IsValidKeyId(key.KeyVersion) || !IsValidWrappedLength(key.Value))
            {
                throw new CryptographicException();
            }

            var version = new Uri(key.KeyVersion);
            // Only the version may change during rotation. Never follow stored arbitrary vault URIs.
            if (version.Host != keyId.Host || version.Segments[2] != keyId.Segments[2])
            {
                throw new CryptographicException();
            }

            var result = await createClient(version).UnwrapKeyAsync(KeyWrapAlgorithm.RsaOaep256, key.Value, cancellationToken);
            plaintext = result.Key;
            cancellationToken.ThrowIfCancellationRequested();
            if (result.Algorithm != KeyWrapAlgorithm.RsaOaep256 ||
                result.KeyId != version.AbsoluteUri || plaintext is not { Length: 32 })
            {
                throw new CryptographicException();
            }

            return plaintext;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext);
            throw;
        }
        catch
        {
            if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext);
            throw new AccessStoreUnavailableException();
        }
    }

    private static bool IsValidWrappedLength(byte[]? value) => value?.Length is 256 or 384 or 512;
}

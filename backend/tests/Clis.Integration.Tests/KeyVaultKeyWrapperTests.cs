using System.Security.Cryptography;
using Azure;
using Azure.Security.KeyVault.Keys;
using Azure.Security.KeyVault.Keys.Cryptography;
using Clis.Application.Access;
using Clis.Infrastructure.Access;

namespace Clis.Integration.Tests;

public sealed class KeyVaultKeyWrapperTests
{
    private const string OldId = "https://synthetic-vault.vault.azure.net/keys/envelope/11111111111111111111111111111111";
    private const string NewId = "https://synthetic-vault.vault.azure.net/keys/envelope/22222222222222222222222222222222";

    [Fact]
    public async Task Envelope_round_trips_and_rotation_uses_the_stored_version_with_RSA_OAEP_256()
    {
        using var oldRsa = RSA.Create(2048);
        using var newRsa = RSA.Create(2048);
        var calls = new List<string>();
        CryptographyClient Client(Uri id)
        {
            calls.Add(id.AbsoluteUri);
            return new SyntheticClient(id.AbsoluteUri, id.AbsoluteUri == OldId ? oldRsa : newRsa);
        }
        var oldProtector = new EnvelopeSecretProtector(new KeyVaultKeyWrapper(new Uri(OldId), Client));
        var rotated = new EnvelopeSecretProtector(new KeyVaultKeyWrapper(new Uri(NewId), Client));
        byte[] secret = [1, 2, 3, 4];
        var before = await oldProtector.ProtectAsync(secret, "synthetic", default);
        var after = await rotated.ProtectAsync(secret, "synthetic", default);

        Assert.Equal(OldId, before.WrappedKey.KeyVersion);
        Assert.Equal(NewId, after.WrappedKey.KeyVersion);
        Assert.Equal(secret, await rotated.UnprotectAsync(before, "synthetic", default));
        Assert.Equal(secret, await rotated.UnprotectAsync(after, "synthetic", default));
        Assert.Equal([OldId, NewId, OldId, NewId], calls);
        before.WrappedKey.Value[0] ^= 1;
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => rotated.UnprotectAsync(before, "synthetic", default));
    }

    public static TheoryData<string> InvalidIds => new()
    {
        "", "http://synthetic-vault.vault.azure.net/keys/envelope/11111111111111111111111111111111",
        OldId + "?api-version=7.4", OldId + "#fragment", OldId + "/",
        OldId.Replace("https://", "https://user@"), OldId.Replace(".net/", ".net:443/"),
        OldId.Replace(".net/", ".net:8443/"), OldId.Replace("azure.net", "azure.net.evil.invalid"),
        OldId.Replace("azure.net", "azure.cn"), OldId.Replace("azure.net", "usgovcloudapi.net"),
        OldId.Replace("synthetic-vault", "synthetic--vault"), OldId.Replace("/keys/", "/secrets/"),
        OldId.Replace("/envelope/", "/%65nvelope/"), OldId.Replace("/envelope/", "/../"),
        "https://synthetic-vault.vault.azure.net/keys/envelope", OldId.Replace("11111111111111111111111111111111", "latest"),
        OldId.Replace("envelope", new string((char)97, 100))
    };

    [Theory]
    [MemberData(nameof(InvalidIds))]
    public void Rejects_noncanonical_unversioned_nonpublic_or_overlong_key_URIs(string id)
    {
        Assert.False(KeyVaultKeyWrapper.IsValidKeyId(id));
    }

    [Fact]
    public void Invalid_configuration_is_rejected_before_client_creation()
    {
        Assert.Throws<ArgumentException>(() => new KeyVaultKeyWrapper(new Uri("https://example.invalid"), _ => throw new Xunit.Sdk.XunitException("Client must not be created.")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(31)]
    [InlineData(33)]
    public async Task Rejects_non_AES_256_input_without_calling_the_provider(int length)
    {
        using var forbidden = new ForbiddenCalls();
        var wrapper = forbidden.Wrapper;
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => wrapper.WrapAsync(new byte[length], default));
    }

    [Fact]
    public async Task Rejects_null_input_generically_without_provider_calls()
    {
        using var forbidden = new ForbiddenCalls();
        var wrapper = forbidden.Wrapper;
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => wrapper.WrapAsync(null!, default));
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => wrapper.UnwrapAsync(null!, default));
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => wrapper.UnwrapAsync(new WrappedKey(null!, OldId), default));
    }

    [Theory]
    [InlineData("https://other-vault.vault.azure.net/keys/envelope/11111111111111111111111111111111", 256)]
    [InlineData("https://synthetic-vault.vault.azure.net/keys/other/11111111111111111111111111111111", 256)]
    [InlineData("https://synthetic-vault.vault.azure.net/keys/Envelope/11111111111111111111111111111111", 256)]
    [InlineData("bad", 256)]
    [InlineData(OldId, 0)]
    [InlineData(OldId, 255)]
    [InlineData(OldId, 513)]
    public async Task Rejects_stored_endpoint_substitution_and_malformed_ciphertext_before_provider_calls(string id, int length)
    {
        using var forbidden = new ForbiddenCalls();
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => forbidden.Wrapper.UnwrapAsync(new WrappedKey(new byte[length], id), default));
    }

    [Fact]
    public async Task Precancelled_calls_do_not_create_a_client()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var forbidden = new ForbiddenCalls();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => forbidden.Wrapper.WrapAsync(new byte[32], cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => forbidden.Wrapper.UnwrapAsync(new WrappedKey(new byte[256], OldId), cancellation.Token));
    }

    [Theory]
    [InlineData("provider")]
    [InlineData("timeout")]
    [InlineData("version")]
    [InlineData("algorithm")]
    [InlineData("length")]
    public async Task Provider_failures_and_invalid_responses_are_generic_and_failed_unwrap_keys_are_zeroed(string fault)
    {
        using var rsa = RSA.Create(2048);
        var client = new SyntheticClient(OldId, rsa) { Fault = fault };
        var wrapper = new KeyVaultKeyWrapper(new Uri(OldId), _ => client);
        var wrapError = await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => wrapper.WrapAsync(new byte[32], default));
        var unwrapError = await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => wrapper.UnwrapAsync(new WrappedKey(rsa.Encrypt(Enumerable.Repeat((byte)88, 32).ToArray(), RSAEncryptionPadding.OaepSHA256), OldId), default));
        foreach (var error in new[] { wrapError, unwrapError })
        {
            Assert.Equal("The access store is unavailable.", error.Message);
            Assert.Null(error.InnerException);
            Assert.DoesNotContain("synthetic-provider-detail", error.ToString());
        }
        if (client.LastUnwrapped is not null) Assert.All(client.LastUnwrapped, value => Assert.Equal(0, value));
    }

    [Fact]
    public async Task Inflight_cancellation_is_forwarded_and_preserved_and_unwrap_buffer_is_zeroed()
    {
        using var rsa = RSA.Create(2048);
        using var cancellation = new CancellationTokenSource();
        var client = new SyntheticClient(OldId, rsa) { Cancel = cancellation.Cancel };
        var wrapper = new KeyVaultKeyWrapper(new Uri(OldId), _ => client);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wrapper.UnwrapAsync(new WrappedKey(rsa.Encrypt(Enumerable.Repeat((byte)88, 32).ToArray(), RSAEncryptionPadding.OaepSHA256), OldId), cancellation.Token));
        Assert.Equal(cancellation.Token, client.Token);
        Assert.All(client.LastUnwrapped!, value => Assert.Equal(0, value));
        using var wrappingCancellation = new CancellationTokenSource();
        client.Cancel = wrappingCancellation.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wrapper.WrapAsync(new byte[32], wrappingCancellation.Token));
        Assert.Equal(wrappingCancellation.Token, client.Token);
    }

    private sealed class ForbiddenCalls : IDisposable
    {
        private int calls;
        public KeyVaultKeyWrapper Wrapper => new(new Uri(OldId), _ =>
        {
            calls++;
            throw new InvalidOperationException();
        });
        public void Dispose() => Assert.Equal(0, calls);
    }

    private sealed class SyntheticClient(string id, RSA rsa) : CryptographyClient
    {
        public string? Fault { get; init; }
        public Action? Cancel { get; set; }
        public byte[]? LastUnwrapped { get; private set; }
        public CancellationToken Token { get; private set; }

        public override Task<WrapResult> WrapKeyAsync(KeyWrapAlgorithm algorithm, byte[] key, CancellationToken cancellationToken = default)
        {
            Before(algorithm, cancellationToken);
            var encrypted = Fault == "length" ? new byte[1] : rsa.Encrypt(key, RSAEncryptionPadding.OaepSHA256);
            Cancel?.Invoke();
            return Task.FromResult(CryptographyModelFactory.WrapResult(ResultId(), encrypted, ResultAlgorithm()));
        }

        public override Task<UnwrapResult> UnwrapKeyAsync(KeyWrapAlgorithm algorithm, byte[] encryptedKey, CancellationToken cancellationToken = default)
        {
            Before(algorithm, cancellationToken);
            LastUnwrapped = Fault == "length" ? Enumerable.Repeat((byte)99, 16).ToArray() : rsa.Decrypt(encryptedKey, RSAEncryptionPadding.OaepSHA256);
            Cancel?.Invoke();
            return Task.FromResult(CryptographyModelFactory.UnwrapResult(ResultId(), LastUnwrapped, ResultAlgorithm()));
        }

        private void Before(KeyWrapAlgorithm algorithm, CancellationToken token)
        {
            Assert.Equal(KeyWrapAlgorithm.RsaOaep256, algorithm);
            Token = token;
            if (Fault == "provider") throw new RequestFailedException(403, "synthetic-provider-detail");
            if (Fault == "timeout") throw new OperationCanceledException("synthetic-provider-detail");
        }

        private string ResultId() => Fault == "version" ? NewId : id;
        private KeyWrapAlgorithm ResultAlgorithm() => Fault == "algorithm" ? KeyWrapAlgorithm.RsaOaep : KeyWrapAlgorithm.RsaOaep256;
    }
}

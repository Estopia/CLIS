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

    [Fact]
    public async Task Unwrap_failures_surface_only_as_unavailable()
    {
        var sealedSecret = await new EnvelopeSecretProtector(new TestKeyWrapper()).ProtectAsync(Secret, "p", default);
        var protector = new EnvelopeSecretProtector(new TestKeyWrapper { Fail = true });
        var error = await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => protector.UnprotectAsync(sealedSecret, "p", default));
        Assert.DoesNotContain("synthetic-key-service-detail", error.ToString());
    }

    [Fact]
    public async Task Protect_zeroes_the_data_key_when_wrapping_fails()
    {
        var wrapper = new TestKeyWrapper { Fail = true };
        var protector = new EnvelopeSecretProtector(wrapper);
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => protector.ProtectAsync(Secret, "p", default));
        AssertZeroed(wrapper.LastWrappedDataKey);
    }

    [Fact]
    public async Task Protect_zeroes_the_data_key_after_success()
    {
        var wrapper = new TestKeyWrapper();
        await new EnvelopeSecretProtector(wrapper).ProtectAsync(Secret, "p", default);
        AssertZeroed(wrapper.LastWrappedDataKey);
    }

    [Fact]
    public async Task Unprotect_zeroes_the_data_key_after_success()
    {
        var wrapper = new TestKeyWrapper();
        var protector = new EnvelopeSecretProtector(wrapper);
        var sealedSecret = await protector.ProtectAsync(Secret, "p", default);
        await protector.UnprotectAsync(sealedSecret, "p", default);
        AssertZeroed(wrapper.LastUnwrappedDataKey);
    }

    [Fact]
    public async Task Unprotect_zeroes_the_data_key_when_the_purpose_does_not_match()
    {
        var wrapper = new TestKeyWrapper();
        var protector = new EnvelopeSecretProtector(wrapper);
        var sealedSecret = await protector.ProtectAsync(Secret, "a", default);
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => protector.UnprotectAsync(sealedSecret, "b", default));
        AssertZeroed(wrapper.LastUnwrappedDataKey);
    }

    [Fact]
    public async Task Unprotect_zeroes_the_data_key_when_cipher_construction_fails()
    {
        var wrapper = new TestKeyWrapper { UnwrapInvalidKeyLength = true };
        var protector = new EnvelopeSecretProtector(wrapper);
        var sealedSecret = await protector.ProtectAsync(Secret, "p", default);
        await Assert.ThrowsAsync<AccessStoreUnavailableException>(() => protector.UnprotectAsync(sealedSecret, "p", default));
        AssertZeroed(wrapper.LastUnwrappedDataKey);
    }

    [Fact]
    public async Task Protect_surfaces_a_key_service_timeout_without_caller_cancellation_as_unavailable()
    {
        var wrapper = new TestKeyWrapper { Failure = new TaskCanceledException("synthetic-timeout-detail") };
        var error = await Assert.ThrowsAsync<AccessStoreUnavailableException>(() =>
            new EnvelopeSecretProtector(wrapper).ProtectAsync(Secret, "p", default));
        Assert.DoesNotContain("synthetic-timeout-detail", error.ToString());
        AssertZeroed(wrapper.LastWrappedDataKey);
    }

    [Fact]
    public async Task Unprotect_surfaces_a_key_service_timeout_without_caller_cancellation_as_unavailable()
    {
        var sealedSecret = await new EnvelopeSecretProtector(new TestKeyWrapper()).ProtectAsync(Secret, "p", default);
        var wrapper = new TestKeyWrapper { Failure = new TaskCanceledException("synthetic-timeout-detail") };
        var error = await Assert.ThrowsAsync<AccessStoreUnavailableException>(() =>
            new EnvelopeSecretProtector(wrapper).UnprotectAsync(sealedSecret, "p", default));
        Assert.DoesNotContain("synthetic-timeout-detail", error.ToString());
    }

    [Fact]
    public async Task Protect_propagates_caller_cancellation_and_still_zeroes_the_data_key()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var wrapper = new TestKeyWrapper { Failure = new OperationCanceledException(source.Token) };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new EnvelopeSecretProtector(wrapper).ProtectAsync(Secret, "p", source.Token));
        AssertZeroed(wrapper.LastWrappedDataKey);
    }

    [Fact]
    public async Task Unprotect_propagates_caller_cancellation()
    {
        var sealedSecret = await new EnvelopeSecretProtector(new TestKeyWrapper()).ProtectAsync(Secret, "p", default);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var wrapper = new TestKeyWrapper { Failure = new OperationCanceledException(source.Token) };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new EnvelopeSecretProtector(wrapper).UnprotectAsync(sealedSecret, "p", source.Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(257)]
    public async Task An_empty_or_oversized_purpose_is_a_programmer_error_without_touching_the_key_service(int length)
    {
        var wrapper = new TestKeyWrapper();
        var protector = new EnvelopeSecretProtector(wrapper);
        var sealedSecret = await protector.ProtectAsync(Secret, "p", default);
        wrapper.Reset();
        var purpose = new string('p', length);

        var protect = await Assert.ThrowsAsync<ArgumentException>(() => protector.ProtectAsync(Secret, purpose, default));
        var unprotect = await Assert.ThrowsAsync<ArgumentException>(() => protector.UnprotectAsync(sealedSecret, purpose, default));

        Assert.Equal("purpose", protect.ParamName);
        Assert.Equal("purpose", unprotect.ParamName);
        Assert.Equal(0, wrapper.Calls);
    }

    [Fact]
    public async Task A_purpose_of_exactly_256_characters_round_trips()
    {
        var protector = new EnvelopeSecretProtector(new TestKeyWrapper());
        var purpose = new string('p', 256);
        var sealedSecret = await protector.ProtectAsync(Secret, purpose, default);
        Assert.Equal(Secret, await protector.UnprotectAsync(sealedSecret, purpose, default));
    }

    private static void AssertZeroed(byte[]? key)
    {
        Assert.NotNull(key);
        Assert.NotEmpty(key);
        Assert.All(key, value => Assert.Equal(0, value));
    }

    private sealed class TestKeyWrapper : IKeyWrapper
    {
        private readonly byte[] keyEncryptionKey = RandomNumberGenerator.GetBytes(32);
        public bool Fail { get; init; }
        public Exception? Failure { get; init; }
        public bool UnwrapInvalidKeyLength { get; init; }
        public byte[]? LastWrappedDataKey { get; private set; }
        public byte[]? LastUnwrappedDataKey { get; private set; }
        public int Calls { get; private set; }

        public void Reset() => Calls = 0;

        public Task<WrappedKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken)
        {
            Calls++;
            LastWrappedDataKey = dataKey;
            if (Failure is not null) throw Failure;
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
            Calls++;
            if (Failure is not null) throw Failure;
            if (Fail) throw new InvalidOperationException("synthetic-key-service-detail");
            var value = key.Value;
            var plaintext = new byte[value.Length - 28];
            using var aes = new AesGcm(keyEncryptionKey, 16);
            aes.Decrypt(value[..12], value[28..], value[12..28], plaintext);
            LastUnwrappedDataKey = UnwrapInvalidKeyLength ? plaintext[..5] : plaintext;
            return Task.FromResult(LastUnwrappedDataKey);
        }
    }
}

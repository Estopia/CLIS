using System.Security.Cryptography;
using Clis.Application.Access;

namespace Clis.Infrastructure.Access;

public sealed class EnvelopeSecretProtector : ISecretProtector
{
    private readonly IKeyWrapper keyWrapper;

    public EnvelopeSecretProtector(IKeyWrapper keyWrapper)
    {
        this.keyWrapper = keyWrapper;
    }

    public async Task<ProtectedSecret> ProtectAsync(byte[] plaintext, string purpose, CancellationToken cancellationToken)
    {
        try
        {
            var dek = RandomNumberGenerator.GetBytes(32);
            var nonce = RandomNumberGenerator.GetBytes(12);
            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[16];

            using (var aes = new AesGcm(dek, 16))
            {
                aes.Encrypt(nonce, plaintext, ciphertext, tag, System.Text.Encoding.UTF8.GetBytes(purpose));
            }

            var wrappedKey = await keyWrapper.WrapAsync(dek, cancellationToken);

            CryptographicOperations.ZeroMemory(dek);

            return new ProtectedSecret(ciphertext, nonce, tag, wrappedKey);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            throw new AccessStoreUnavailableException();
        }
    }

    public async Task<byte[]> UnprotectAsync(ProtectedSecret secret, string purpose, CancellationToken cancellationToken)
    {
        try
        {
            var dek = await keyWrapper.UnwrapAsync(secret.WrappedKey, cancellationToken);

            var plaintext = new byte[secret.Ciphertext.Length];

            using (var aes = new AesGcm(dek, 16))
            {
                aes.Decrypt(secret.Nonce, secret.Ciphertext, secret.Tag, plaintext, System.Text.Encoding.UTF8.GetBytes(purpose));
            }

            CryptographicOperations.ZeroMemory(dek);

            return plaintext;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            throw new AccessStoreUnavailableException();
        }
    }
}

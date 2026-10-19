using System.Security.Cryptography;
using System.Text;
using Clis.Application.Access;

namespace Clis.Infrastructure.Access;

public sealed class EnvelopeSecretProtector : ISecretProtector
{
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const int MaxPurposeLength = 256;

    private readonly IKeyWrapper keyWrapper;

    public EnvelopeSecretProtector(IKeyWrapper keyWrapper)
    {
        this.keyWrapper = keyWrapper;
    }

    public async Task<ProtectedSecret> ProtectAsync(byte[] plaintext, string purpose, CancellationToken cancellationToken)
    {
        RequireValidPurpose(purpose);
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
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
        RequireValidPurpose(purpose);
        byte[]? dataKey = null;
        try
        {
            dataKey = await keyWrapper.UnwrapAsync(secret.WrappedKey, cancellationToken);
            var plaintext = new byte[secret.Ciphertext.Length];

            using var aes = new AesGcm(dataKey, TagBytes);
            aes.Decrypt(secret.Nonce, secret.Ciphertext, secret.Tag, plaintext, Encoding.UTF8.GetBytes(purpose));
            return plaintext;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            throw new AccessStoreUnavailableException();
        }
        finally
        {
            if (dataKey is not null) CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    private static void RequireValidPurpose(string purpose)
    {
        if (string.IsNullOrEmpty(purpose) || purpose.Length > MaxPurposeLength)
        {
            throw new ArgumentException("The purpose must be 1 to 256 characters.", nameof(purpose));
        }
    }
}

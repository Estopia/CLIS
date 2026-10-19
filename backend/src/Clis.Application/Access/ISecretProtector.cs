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

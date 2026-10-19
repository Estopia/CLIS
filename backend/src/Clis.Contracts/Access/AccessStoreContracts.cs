namespace Clis.Contracts.Access;

public sealed record CreateSignInTransactionRequest(string TransactionDigest, string State, string Nonce, string CodeVerifier);

public sealed record ClaimedSignInTransactionResponse(string State, string Nonce, string CodeVerifier, long CreatedAtUnixMilliseconds, long ExpiresAtUnixMilliseconds);

public sealed record CompleteSignInRequest(string TransactionDigest, string SessionDigest, string? PreviousSessionDigest, string AccessToken);

public sealed record StoredSessionResponse(string TenantId, string ObjectId, string AccessToken, long CreatedAtUnixMilliseconds, long ExpiresAtUnixMilliseconds);

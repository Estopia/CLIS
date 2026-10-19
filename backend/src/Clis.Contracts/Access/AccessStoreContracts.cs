namespace Clis.Contracts.Access;

public record CreateSignInTransactionRequest(string TransactionDigest, string State, string Nonce, string CodeVerifier);

public record ClaimedSignInTransactionResponse(string State, string Nonce, string CodeVerifier, long CreatedAtUnixMilliseconds, long ExpiresAtUnixMilliseconds);

public record CompleteSignInRequest(string TransactionDigest, string SessionDigest, string? PreviousSessionDigest, string AccessToken);

public record StoredSessionResponse(string TenantId, string ObjectId, string AccessToken, long CreatedAtUnixMilliseconds, long ExpiresAtUnixMilliseconds);

using Clis.Api.Security;
using Clis.Application.Access;
using Clis.Contracts.Access;
using Microsoft.AspNetCore.Mvc;

namespace Clis.Api.Endpoints;

public static class AccessStoreEndpoints
{
    private const int MaxFieldLength = 256;
    private const int MaxTokenLength = 16384;
    private const long MaxBodyBytes = 32 * 1024;

    public static IEndpointRouteBuilder MapAccessStoreEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/internal/v1/access")
            .RequireAuthorization(AccessStoreRegistration.Policy)
            .RequireRateLimiting(AccessStoreRegistration.RateLimitPolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .AddEndpointFilter<NoStoreFilter>()
            .AddEndpointFilter<HttpsOnlyFilter>()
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
                request.SessionDigest == digest || (request.PreviousSessionDigest is not null &&
                    (!AccessDigest.IsValid(request.PreviousSessionDigest) || request.PreviousSessionDigest == request.SessionDigest)) ||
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

    private sealed class NoStoreFilter : IEndpointFilter
    {
        public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
        {
            var headers = context.HttpContext.Response.Headers;
            headers.CacheControl = "no-store";
            headers.Pragma = "no-cache";
            return next(context);
        }
    }

    private sealed class HttpsOnlyFilter : IEndpointFilter
    {
        public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
            context.HttpContext.Request.IsHttps
                ? next(context)
                : ValueTask.FromResult<object?>(Results.StatusCode(StatusCodes.Status400BadRequest));
    }

    private sealed class UnavailableFilter(ILogger<UnavailableFilter> logger) : IEndpointFilter
    {
        public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
        {
            try
            {
                return await next(context);
            }
            catch (AccessStoreUnavailableException exception)
            {
                // Type name only: messages and stacks must never reach logs on this path.
                logger.LogWarning("Access store unavailable: {ExceptionType}.", exception.GetType().Name);
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        }
    }
}

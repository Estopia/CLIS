using System.Net;
using System.Net.Http.Json;
using Clis.Application.Access;
using Clis.Contracts.Access;
using Microsoft.Extensions.DependencyInjection;

namespace Clis.Integration.Tests;

public sealed class AccessStoreEndpointTests
{
    private static readonly string Transaction = new('a', 64);
    private static readonly string Session = new('b', 64);
    private static readonly string Previous = new('c', 64);
    private static readonly string ClaimDigest = new('d', 64);
    private static readonly string CancelDigest = new('e', 64);
    private static readonly string DeleteDigest = new('9', 64);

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
        var claim = await client.PostAsync($"/internal/v1/access/transactions/{ClaimDigest}/claim", null);
        Assert.Equal(new ClaimedSignInTransactionResponse("s", "n", "v", 1_000, 2_000), await claim.Content.ReadFromJsonAsync<ClaimedSignInTransactionResponse>());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/internal/v1/access/transactions/{CancelDigest}/cancel", null)).StatusCode);
        var session = await client.GetFromJsonAsync<StoredSessionResponse>($"/internal/v1/access/sessions/{Session}");
        Assert.Equal(new StoredSessionResponse(host.Identity.Tenant.ToString(), host.Identity.Subject.ToString(), "synthetic-token", 1_000, 2_000), session);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/internal/v1/access/sessions/{DeleteDigest}")).StatusCode);
        Assert.Equal(
        [
            new StoreCall("create", new NewSignInTransaction(Transaction, "s", "n", "v")),
            new StoreCall("claim", ClaimDigest),
            new StoreCall("cancel", CancelDigest),
            new StoreCall("get", Session),
            new StoreCall("delete", DeleteDigest)
        ], host.Store.Invocations);
    }

    [Fact]
    public async Task Every_access_response_is_marked_uncacheable()
    {
        await using var host = new AccessStoreHost();
        using var client = host.Client(host.Identity.WorkloadToken());
        host.Store.Session = new StoredSession(new AccessSubject(host.Identity.Tenant, host.Identity.Subject), "synthetic-token",
            DateTimeOffset.FromUnixTimeMilliseconds(1_000), DateTimeOffset.FromUnixTimeMilliseconds(2_000));

        var responses = new List<HttpResponseMessage>
        {
            await client.GetAsync($"/internal/v1/access/sessions/{Session}"),
            await client.PostAsync($"/internal/v1/access/transactions/{Transaction}/claim", null),
            await client.PostAsync($"/internal/v1/access/transactions/{Transaction}/cancel", null),
            await client.DeleteAsync($"/internal/v1/access/sessions/{Session}"),
            await client.GetAsync("/internal/v1/access/sessions/invalid")
        };
        host.Store.Unavailable = true;
        responses.Add(await client.GetAsync($"/internal/v1/access/sessions/{Session}"));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.NoContent, HttpStatusCode.NoContent,
            HttpStatusCode.BadRequest, HttpStatusCode.ServiceUnavailable], responses.Select(response => response.StatusCode));
        foreach (var response in responses)
        {
            Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
            Assert.Equal("no-cache", Assert.Single(response.Headers.Pragma).Name);
            response.Dispose();
        }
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

    [Fact]
    public async Task Completion_rejects_a_previous_session_equal_to_the_new_session_before_validation_or_store()
    {
        await using var host = new AccessStoreHost();
        using var client = host.Client(host.Identity.WorkloadToken());
        var response = await client.PostAsJsonAsync($"/internal/v1/access/transactions/{Transaction}/complete",
            new CompleteSignInRequest(Transaction, Session, Session, host.Identity.UserToken()));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Store.Calls);
    }

    [Fact]
    public async Task Completion_with_a_token_expired_within_clock_skew_is_a_conflict_without_a_store_call()
    {
        await using var host = new AccessStoreHost();
        using var client = host.Client(host.Identity.WorkloadToken());
        var token = host.Identity.UserToken(lifetime: TimeSpan.FromSeconds(-10));
        var response = await client.PostAsJsonAsync($"/internal/v1/access/transactions/{Transaction}/complete",
            new CompleteSignInRequest(Transaction, Session, null, token));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(host.Store.Calls);
    }

    [Theory]
    [InlineData("transaction-digest")]
    [InlineData("empty-state")]
    [InlineData("whitespace-nonce")]
    [InlineData("empty-verifier")]
    [InlineData("oversized-state")]
    [InlineData("oversized-nonce")]
    [InlineData("oversized-verifier")]
    public async Task Malformed_create_requests_are_400_without_store_calls(string fault)
    {
        await using var host = new AccessStoreHost();
        using var client = host.Client(host.Identity.WorkloadToken());
        var oversized = new string('x', 257);
        var request = fault switch
        {
            "transaction-digest" => new CreateSignInTransactionRequest("A".PadRight(64, 'A'), "s", "n", "v"),
            "empty-state" => new CreateSignInTransactionRequest(Transaction, "", "n", "v"),
            "whitespace-nonce" => new CreateSignInTransactionRequest(Transaction, "s", " ", "v"),
            "empty-verifier" => new CreateSignInTransactionRequest(Transaction, "s", "n", ""),
            "oversized-state" => new CreateSignInTransactionRequest(Transaction, oversized, "n", "v"),
            "oversized-nonce" => new CreateSignInTransactionRequest(Transaction, "s", oversized, "v"),
            _ => new CreateSignInTransactionRequest(Transaction, "s", "n", oversized)
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/internal/v1/access/transactions", request)).StatusCode);
        Assert.Empty(host.Store.Calls);
    }

    [Theory]
    [InlineData("POST", "/internal/v1/access/transactions/invalid/claim")]
    [InlineData("POST", "/internal/v1/access/transactions/invalid/cancel")]
    [InlineData("GET", "/internal/v1/access/sessions/invalid")]
    [InlineData("DELETE", "/internal/v1/access/sessions/invalid")]
    [InlineData("GET", "/internal/v1/access/sessions/BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB")]
    public async Task Invalid_route_digests_are_400_without_store_calls(string method, string path)
    {
        await using var host = new AccessStoreHost();
        using var client = host.Client(host.Identity.WorkloadToken());
        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Store.Calls);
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
    public async Task The_default_registration_is_the_unavailable_store_and_a_valid_workload_gets_503()
    {
        await using var host = new AccessStoreHost(useDefaultStore: true);
        using (var scope = host.Factory.Services.CreateScope())
        {
            Assert.IsType<Clis.Infrastructure.Access.UnavailableAccessSessionStore>(scope.ServiceProvider.GetRequiredService<IAccessSessionStore>());
        }

        using var client = host.Client(host.Identity.WorkloadToken());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync($"/internal/v1/access/sessions/{Session}")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync("/internal/v1/access/transactions",
            new CreateSignInTransactionRequest(Transaction, "s", "n", "v"))).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync($"/internal/v1/access/transactions/{Transaction}/complete",
            new CompleteSignInRequest(Transaction, Session, null, host.Identity.UserToken()))).StatusCode);
    }

    [Fact]
    public async Task Rate_limits_are_partitioned_per_approved_workload_caller_and_throttle_with_a_generic_problem()
    {
        await using var host = new AccessStoreHost(permitLimit: 2);
        var tokenA = host.Identity.WorkloadToken();
        var tokenB = host.Identity.WorkloadTokenFor(host.Identity.SecondWorkloadClient);
        using var callerA = host.Client(tokenA);
        using var callerB = host.Client(tokenB);
        var path = $"/internal/v1/access/sessions/{Session}";

        var first = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++) first.Add((await callerA.GetAsync(path)).StatusCode);
        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests], first);

        var second = new List<HttpStatusCode>();
        for (var i = 0; i < 2; i++) second.Add((await callerB.GetAsync(path)).StatusCode);
        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound], second);

        using var throttledA = await callerA.GetAsync(path);
        using var throttledB = await callerB.GetAsync(path);
        foreach (var (response, token) in new[] { (throttledA, tokenA), (throttledB, tokenB) })
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain(token, body);
            Assert.DoesNotContain("Bearer", body);
            var problem = System.Text.Json.JsonDocument.Parse(body).RootElement;
            Assert.Equal(429, problem.GetProperty("status").GetInt32());
        }
    }
}

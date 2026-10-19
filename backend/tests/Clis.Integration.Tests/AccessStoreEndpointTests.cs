using System.Net;
using System.Net.Http.Json;
using Clis.Application.Access;
using Clis.Contracts.Access;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Clis.Integration.Tests;

public sealed class AccessStoreEndpointTests
{
    private static readonly string Transaction = new('a', 64);
    private static readonly string Session = new('b', 64);
    private static readonly string Previous = new('c', 64);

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
        var claim = await client.PostAsync($"/internal/v1/access/transactions/{Transaction}/claim", null);
        Assert.Equal(new ClaimedSignInTransactionResponse("s", "n", "v", 1_000, 2_000), await claim.Content.ReadFromJsonAsync<ClaimedSignInTransactionResponse>());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/internal/v1/access/transactions/{Transaction}/cancel", null)).StatusCode);
        var session = await client.GetFromJsonAsync<StoredSessionResponse>($"/internal/v1/access/sessions/{Session}");
        Assert.Equal(new StoredSessionResponse(host.Identity.Tenant.ToString(), host.Identity.Subject.ToString(), "synthetic-token", 1_000, 2_000), session);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/internal/v1/access/sessions/{Session}")).StatusCode);
        Assert.Equal(["create", "claim", "cancel", "get", "delete"], host.Store.Calls);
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
    public async Task The_default_unavailable_store_returns_503_even_for_a_valid_workload()
    {
        await using var host = new AccessStoreHost();
        await using var factory = host.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IAccessSessionStore, Clis.Infrastructure.Access.UnavailableAccessSessionStore>()));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", host.Identity.WorkloadToken());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync($"/internal/v1/access/sessions/{Session}")).StatusCode);
    }

    [Fact]
    public async Task Requests_beyond_the_workload_limit_are_throttled()
    {
        await using var host = new AccessStoreHost(permitLimit: 2);
        using var client = host.Client(host.Identity.WorkloadToken());
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++) statuses.Add((await client.GetAsync($"/internal/v1/access/sessions/{Session}")).StatusCode);
        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests], statuses);
    }
}

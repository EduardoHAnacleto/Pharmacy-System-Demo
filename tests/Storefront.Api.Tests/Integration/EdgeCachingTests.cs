using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// What Cloudflare is allowed to keep, and what it is not.
/// </summary>
/// <remarks>
/// The cache rule in front of the API marks /api/v1 GETs eligible and then
/// defers to these headers, so the headers are the whole policy (ADR 0009).
/// </remarks>
[Collection(ApiCollection.Name)]
public class EdgeCachingTests
{
    private readonly ApiFixture _fixture;

    public EdgeCachingTests(ApiFixture fixture) => _fixture = fixture;

    // ===============================
    // CACHEABLE PUBLIC READS
    // ===============================

    [SkippableTheory]
    [InlineData("/api/v1/item-promotions/active?page=1&pageSize=12")]
    [InlineData("/api/v1/item-promotions/categories/all")]
    [InlineData("/api/v1/store-settings")]
    public async Task PublicReads_MayBeKeptByTheEdgeForUnderAMinute(string url)
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var cacheControl = response.Headers.CacheControl!;
        Assert.True(cacheControl.Public);
        Assert.Equal(TimeSpan.FromSeconds(15), cacheControl.MaxAge);
        Assert.Equal(TimeSpan.FromSeconds(45), cacheControl.SharedMaxAge);

        // Browser plus edge: the "about a minute" agreed in ADR 0009.
        Assert.True(cacheControl.MaxAge + cacheControl.SharedMaxAge <= TimeSpan.FromMinutes(1));
    }

    [SkippableFact]
    public async Task PublicReads_AnswerCorsEvenWhenTheRequestCarriedNoOrigin()
    {
        // The first request to a URL decides what Cloudflare keeps. A crawler or
        // a health check sends no Origin; ASP.NET's CORS middleware then writes no
        // Access-Control-Allow-Origin, and Cloudflare ignores Vary: Origin - so
        // every browser served that copy would have the response refused.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var response = await client.GetAsync("/api/v1/item-promotions/active");

        Assert.Equal("*", Header(response, "Access-Control-Allow-Origin"));
        Assert.Null(Header(response, "Access-Control-Allow-Credentials"));
        Assert.DoesNotContain("Origin", response.Headers.Vary, StringComparer.OrdinalIgnoreCase);
    }

    [SkippableFact]
    public async Task PublicReads_UseTheWildcardEvenForAnAllowedOrigin()
    {
        // The same bytes have to be right for whoever asks next, so the answer
        // cannot depend on who asked first.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/store-settings");
        request.Headers.Add("Origin", "http://localhost");

        var response = await client.SendAsync(request);

        Assert.Equal("*", Header(response, "Access-Control-Allow-Origin"));
        Assert.Null(Header(response, "Access-Control-Allow-Credentials"));
    }

    // ===============================
    // NEVER STORED
    // ===============================

    [SkippableFact]
    public async Task AdminReads_AreNeverStored()
    {
        // A cache rule matching /api/v1/* must not be able to keep an admin
        // listing: no-store is the default, and only [EdgeCacheable] lifts it.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var token = await LoginHelper.GetAccessTokenAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/v1/item-promotions?status=Active");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [SkippableTheory]
    [InlineData("/api/v1/item-promotions/all")]
    [InlineData("/api/v1/categories")]
    public async Task TheListsTheAdminScreenEdits_AreNeverStored(string url)
    {
        // The offers table and the categories card re-read these straight after
        // a change; a kept copy showed an archived offer as active, and left a
        // new category out, for up to a minute behind Cloudflare.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var token = await LoginHelper.GetAccessTokenAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.False(response.Headers.CacheControl.Public);
    }

    [SkippableFact]
    public async Task AnErrorFromACacheableEndpoint_IsNotCached()
    {
        // A 404 cached at the edge would outlive the promotion being created.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var response = await client.GetAsync("/api/v1/item-promotions/987654321");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    // ===============================
    // ANALYTICS AS text/plain
    // ===============================

    [SkippableFact]
    public async Task TheEventBeacon_AcceptsJsonSentAsPlainText()
    {
        // text/plain is CORS-safelisted: no preflight per batch, and sendBeacon
        // may send it cross-origin as the page closes.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        using var body = new StringContent(
            """{"events":[{"eventType":"cart_view","sessionKey":"0123456789abcdef0123456789abcdef"}]}""",
            Encoding.UTF8,
            "text/plain");

        var response = await client.PostAsync("/api/v1/analytics/events", body);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [SkippableFact]
    public async Task TheEventBeacon_StillRefusesBodiesThatAreNotJson()
    {
        // The exception is for text/plain carrying JSON, not for any type at all.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        using var body = new StringContent("<events />", Encoding.UTF8, "application/xml");

        var response = await client.PostAsync("/api/v1/analytics/events", body);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [SkippableFact]
    public async Task PlainTextJson_IsRefusedEverywhereElse()
    {
        // Accepting it on every endpoint would let any page on the web post an
        // unpreflighted request to all of them.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        using var body = new StringContent("""{"username":"x","password":"y"}""", Encoding.UTF8, "text/plain");

        var response = await client.PostAsync("/api/v1/auth/login", body);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    // ===============================
    // CLIENT ADDRESS BEHIND THE TUNNEL
    // ===============================

    [SkippableFact]
    public async Task TheLoginLimit_IsPerVisitor_BehindTheProxy()
    {
        // Behind the Cloudflare Tunnel every request arrives from cloudflared.
        // Without the header the per-IP login limit is one limit for everyone,
        // and one script guessing passwords locks every admin out.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        using var host = _fixture.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Proxy:ClientIpHeader", "CF-Connecting-IP");
            builder.UseSetting("RateLimit:LoginPermitLimit", "2");
        });

        using var client = host.CreateClient();

        HttpStatusCode attacker = HttpStatusCode.OK;
        for (var attempt = 0; attempt < 4; attempt++)
            attacker = await FailedLoginFrom(client, "203.0.113.7");

        var neighbour = await FailedLoginFrom(client, "198.51.100.20");

        Assert.Equal(HttpStatusCode.TooManyRequests, attacker);
        Assert.Equal(HttpStatusCode.Unauthorized, neighbour);
    }

    private static async Task<HttpStatusCode> FailedLoginFrom(HttpClient client, string ip)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { username = "no-such-user", password = "bad" }),
        };
        request.Headers.Add("CF-Connecting-IP", ip);

        var response = await client.SendAsync(request);

        return response.StatusCode;
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values)
            ? string.Join(",", values)
            : null;
}

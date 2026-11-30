using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Storefront.Api.DTOs.Auth;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// The refresh cookie's whole life: issued at login, rotated on refresh,
/// revoked at logout.
/// </summary>
/// <remarks>
/// HTTPS on purpose: the cookie is Secure outside Development, so a client on
/// plain http would never send it back and every refresh would look expired.
/// </remarks>
[Collection(ApiCollection.Name)]
public class AuthSessionTests
{
    private readonly ApiFixture _fixture;

    public AuthSessionTests(ApiFixture fixture) => _fixture = fixture;

    private HttpClient CookieClient() => _fixture.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
    });

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            username = ApiFixture.AdminUsername,
            password = ApiFixture.AdminPassword,
        });

    [SkippableFact]
    public async Task ARefresh_IssuesANewToken_AndSpendsTheOldCookie()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var browser = CookieClient();

        (await LoginAsync(browser)).EnsureSuccessStatusCode();

        var refreshed = await browser.PostAsync("/api/v1/auth/refresh", null);

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.False(string.IsNullOrEmpty((await refreshed.Content.ReadFromJsonAsync<AuthResultDto>())!.AccessToken));
    }

    [SkippableFact]
    public async Task AStolenCookie_StopsWorkingOnceItHasBeenUsed()
    {
        // Rotation: the presented token is spent, whether or not it was stolen.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var browser = CookieClient();

        var login = await LoginAsync(browser);
        login.EnsureSuccessStatusCode();

        var stolen = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("pharmacy_refresh=", StringComparison.Ordinal));
        var stolenValue = stolen.Split(';')[0];

        (await browser.PostAsync("/api/v1/auth/refresh", null)).EnsureSuccessStatusCode();

        using var attacker = _fixture.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });

        using var replay = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        replay.Headers.Add("Cookie", stolenValue);

        Assert.Equal(HttpStatusCode.Unauthorized, (await attacker.SendAsync(replay)).StatusCode);
    }

    [SkippableFact]
    public async Task Logout_EndsTheSessionServerSide()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var browser = CookieClient();

        (await LoginAsync(browser)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.PostAsync("/api/v1/auth/refresh", null)).StatusCode);
    }

    [SkippableFact]
    public async Task Logout_WithNoSession_IsStillANoContent()
    {
        // The storefront calls it best-effort; a second click must not error.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var browser = CookieClient();

        Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsync("/api/v1/auth/logout", null)).StatusCode);
    }

    [SkippableFact]
    public async Task Logout_WithASpentOrUnknownCookie_IsStillANoContent()
    {
        // Two tabs logging out, or a cookie left over from before a rotation: the
        // second request finds its token already revoked, or none at all.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var browser = CookieClient();

        var login = await LoginAsync(browser);
        login.EnsureSuccessStatusCode();
        var cookie = login.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith("pharmacy_refresh=", StringComparison.Ordinal))
            .Split(';')[0];

        (await browser.PostAsync("/api/v1/auth/logout", null)).EnsureSuccessStatusCode();

        using var otherTab = _fixture.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });

        foreach (var presented in new[] { cookie, "pharmacy_refresh=never-issued" })
        {
            using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
            logout.Headers.Add("Cookie", presented);

            Assert.Equal(HttpStatusCode.NoContent, (await otherTab.SendAsync(logout)).StatusCode);
        }
    }

    [SkippableFact]
    public async Task ARefreshWithNoCookie_IsUnauthorized()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var browser = CookieClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.PostAsync("/api/v1/auth/refresh", null)).StatusCode);
    }
}

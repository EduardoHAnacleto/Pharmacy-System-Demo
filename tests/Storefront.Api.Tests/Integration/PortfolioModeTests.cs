using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Storefront.Api.Demo;
using Storefront.Api.DTOs.Auth;
using Testcontainers.Redis;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// Boots the API in the Portfolio environment: InMemory database, seeded demo
/// shop, no MySQL. Only Redis is real, as it is in the demo stack.
/// </summary>
public class PortfolioFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    private RedisContainer? _redis;

    /// <summary>Uploads land here, not in the source tree's wwwroot.</summary>
    private readonly string _webRoot =
        Path.Combine(Path.GetTempPath(), $"pharmacy-demo-tests-{Guid.NewGuid():N}");

    public bool DockerAvailable { get; private set; }

    public async Task InitializeAsync()
    {
        try
        {
            _redis = new RedisBuilder().WithImage("redis:7").Build();
            await _redis.StartAsync();
            DockerAvailable = true;
        }
        catch (Exception)
        {
            DockerAvailable = false;
            return;
        }

        Directory.CreateDirectory(Path.Combine(_webRoot, "images", "promotions"));
        _ = Services;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(PortfolioEnvironment.Name);
        builder.UseWebRoot(_webRoot);
        builder.UseSetting("ConnectionStrings:Redis", _redis!.GetConnectionString());
        builder.UseSetting("Demo:DatabaseName", $"tests-{Guid.NewGuid():N}");
        // Resets are driven explicitly by the tests below.
        builder.UseSetting("Demo:ResetIntervalHours", "0");
        builder.UseSetting("RateLimit:LoginPermitLimit", "10000");
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();

        if (_redis != null)
            await _redis.DisposeAsync();

        if (Directory.Exists(_webRoot))
            Directory.Delete(_webRoot, recursive: true);
    }
}

[CollectionDefinition(Name)]
public class PortfolioCollection : ICollectionFixture<PortfolioFixture>
{
    public const string Name = "portfolio";
}

[Collection(PortfolioCollection.Name)]
public class PortfolioModeTests
{
    private const string ActivePromotions =
        "/api/v1/item-promotions/active?page=1&pageSize=50&timeZone=Pacific/Auckland";

    private readonly PortfolioFixture _fixture;

    public PortfolioModeTests(PortfolioFixture fixture) => _fixture = fixture;

    [SkippableFact]
    public async Task Startup_SeedsTheDemoShopWithoutADatabaseServer()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);

        using var settings = await GetJsonAsync(client, "/api/v1/store-settings");
        Assert.Equal("Harbour Lane Pharmacy", settings.RootElement.GetProperty("storeName").GetString());
        Assert.Equal("NZD", settings.RootElement.GetProperty("currency").GetString());

        using var page = await GetJsonAsync(client, ActivePromotions);
        var items = page.RootElement.GetProperty("items");
        Assert.True(items.GetArrayLength() >= 10, $"Only {items.GetArrayLength()} promotions are live.");

        // The artwork went through the real upload storage and is served from it.
        var imageUrl = items[0].GetProperty("imageUrl").GetString();
        var image = await client.GetAsync(imageUrl);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
    }

    [SkippableFact]
    public async Task DemoAccount_SignsInAndRefreshesThroughTheCookie()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        // Server.CreateClient(): the factory's default client would consume Set-Cookie.
        using var client = _fixture.Server.CreateClient();

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { username = "demo", password = "portfolio-demo" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var setCookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        // Secure + SameSite=Strict still reach the API from the storefront on a
        // sibling subdomain: Strict is about the site, not the origin.
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);

        var cookie = setCookie.Split(';')[0];
        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        refresh.Headers.Add("Cookie", cookie);

        var refreshed = await client.SendAsync(refresh);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);

        var result = await refreshed.Content.ReadFromJsonAsync<AuthResultDto>();
        Assert.Equal("Admin", result!.Role);
    }

    [SkippableFact]
    public async Task Reset_DiscardsWhatVisitorsChanged()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { username = "demo", password = "portfolio-demo" });
        var token = (await login.Content.ReadFromJsonAsync<AuthResultDto>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var created = await client.PostAsJsonAsync("/api/v1/categories", new { name = "Visitor edit" });
        Assert.True(created.IsSuccessStatusCode, $"Create returned {created.StatusCode}.");
        Assert.Contains("Visitor edit", await CategoryNamesAsync(client));

        await DemoDatabase.ResetAsync(_fixture.Services);

        var names = await CategoryNamesAsync(client);
        Assert.DoesNotContain("Visitor edit", names);
        Assert.Equal(6, names.Count);
    }

    [SkippableFact]
    public async Task Swagger_IsPublishedInTheDemo()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<List<string>> CategoryNamesAsync(HttpClient client)
    {
        using var categories = await GetJsonAsync(client, "/api/v1/item-promotions/categories/all");

        return categories.RootElement.EnumerateArray()
            .Select(c => c.GetProperty("name").GetString()!)
            .ToList();
    }

    private static async Task<JsonDocument> GetJsonAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();

        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
    }
}

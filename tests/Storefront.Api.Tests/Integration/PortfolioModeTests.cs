using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Storefront.Api.Data;
using Storefront.Api.Demo;
using Storefront.Api.DTOs.Auth;
using Testcontainers.Redis;
using Xunit;
using Xunit.Abstractions;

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
        builder.UseSetting("Demo:RetireAfterSeconds", "2");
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
    private readonly ITestOutputHelper _output;

    public PortfolioModeTests(PortfolioFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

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

    /// <summary>
    /// Readers running flat out while resets happen must never see the store
    /// empty or half-seeded: every read is answered from a complete database.
    /// </summary>
    /// <remarks>
    /// Three kinds of read, because the cache can hide a gap: the promotion list
    /// goes through Redis, while sign-in (users) and the insights funnel (orders)
    /// always read the database.
    /// </remarks>
    [SkippableFact]
    public async Task Reset_NeverExposesAnEmptyOrHalfSeededStore()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var token = await SignInAsync(client);
        var expectedPromotions = await LivePromotionCountAsync(client);
        Assert.True(expectedPromotions > 0);

        var failures = new ConcurrentQueue<string>();
        var reads = 0;
        using var stop = new CancellationTokenSource();

        async Task ReadContinuously()
        {
            using var reader = _fixture.CreateClient();

            while (!stop.IsCancellationRequested)
            {
                var promotions = await LivePromotionCountAsync(reader);
                if (promotions != expectedPromotions)
                    failures.Enqueue($"{promotions} live promotions instead of {expectedPromotions}");

                var login = await reader.PostAsJsonAsync("/api/v1/auth/login", DemoAccount);
                if (login.StatusCode != HttpStatusCode.OK)
                    failures.Enqueue($"sign-in returned {(int)login.StatusCode}");

                using var funnelRequest = new HttpRequestMessage(
                    HttpMethod.Get, "/api/v1/analytics/funnel?from=2000-01-01&to=2100-01-01");
                funnelRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                var funnel = await reader.SendAsync(funnelRequest);
                using var funnelBody = await JsonDocument.ParseAsync(await funnel.Content.ReadAsStreamAsync());
                var orders = funnelBody.RootElement.TryGetProperty("orders", out var o) ? o.GetInt32() : -1;
                if (orders <= 0)
                    failures.Enqueue($"insights reported {orders} orders");

                Interlocked.Add(ref reads, 3);
            }
        }

        const int Resets = 5;
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(ReadContinuously)).ToList();

        for (var i = 0; i < Resets; i++)
            await DemoDatabase.ResetAsync(_fixture.Services);

        await stop.CancelAsync();
        await Task.WhenAll(readers);

        _output.WriteLine($"{reads} reads overlapped {Resets} resets; {failures.Count} saw an incomplete store.");
        Assert.True(reads >= 30, $"Only {reads} reads overlapped the resets.");
        Assert.True(
            failures.IsEmpty,
            $"{failures.Count} of {reads} reads saw an incomplete store, e.g.: "
            + string.Join("; ", failures.Distinct().Take(5)));
    }

    [SkippableFact]
    public async Task Reset_KeepsThePreviousStoreReadableThenRetiresIt()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        var state = _fixture.Services.GetRequiredService<DemoDatabaseState>();
        var previous = state.ActiveName;

        await DemoDatabase.ResetAsync(_fixture.Services);

        Assert.NotEqual(previous, state.ActiveName);

        // Still whole right after the swap: a request that resolved it just before
        // finishes against complete data.
        Assert.True(await UserCountAsync(previous) > 0);

        // Deleted once the grace period (2 s in this fixture) has passed.
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (await UserCountAsync(previous) > 0 && DateTime.UtcNow < deadline)
            await Task.Delay(250);

        Assert.Equal(0, await UserCountAsync(previous));
    }

    [Fact]
    public async Task Readiness_IsUnhealthyUntilTheFirstSeedIsActive()
    {
        var unseeded = new DemoDatabaseState(Microsoft.Extensions.Options.Options.Create(new DemoOptions()));

        var result = await new DemoDataHealthCheck(unseeded)
            .CheckHealthAsync(new HealthCheckContext());

        Assert.False(unseeded.IsSeeded);
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    [SkippableFact]
    public async Task Swagger_IsPublishedInTheDemo()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SkippableFact]
    public async Task Alerts_CarryTheValuesTheAdminWritesThemFrom()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await SignInAsync(client));

        using var alerts = await GetJsonAsync(client, "/api/v1/analytics/alerts");

        // The seed has offers ending within the week. Their alert must carry the
        // offer's name and end date, not only a Portuguese sentence: the admin
        // writes the sentence in the shop's language (en-NZ here) from them.
        var expiring = alerts.RootElement.EnumerateArray()
            .Where(a => a.GetProperty("kind").GetString() == "expiring")
            .ToList();
        Assert.NotEmpty(expiring);
        Assert.All(expiring, alert =>
        {
            Assert.False(string.IsNullOrWhiteSpace(alert.GetProperty("promotionName").GetString()));
            Assert.Equal(JsonValueKind.String, alert.GetProperty("date").ValueKind);
        });
    }

    private async Task<int> UserCountAsync(string databaseName)
    {
        using var scope = _fixture.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<DemoDatabaseTarget>().Name = databaseName;

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.CountAsync();
    }

    private static readonly object DemoAccount = new { username = "demo", password = "portfolio-demo" };

    private static async Task<string> SignInAsync(HttpClient client)
    {
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", DemoAccount);
        login.EnsureSuccessStatusCode();

        return (await login.Content.ReadFromJsonAsync<AuthResultDto>())!.AccessToken;
    }

    private static async Task<int> LivePromotionCountAsync(HttpClient client)
    {
        var response = await client.GetAsync(ActivePromotions);

        // 204 is how the API reports an empty page.
        if (response.StatusCode == HttpStatusCode.NoContent)
            return 0;

        response.EnsureSuccessStatusCode();
        using var page = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        return page.RootElement.GetProperty("items").GetArrayLength();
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

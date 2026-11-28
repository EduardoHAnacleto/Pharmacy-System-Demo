using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Storefront.Api.Data;
using Storefront.Api.Hubs;
using Storefront.Api.Services;

namespace Storefront.Api.Demo;

/// <summary>
/// Creates and resets the Portfolio demo's InMemory database.
/// </summary>
/// <remarks>
/// <c>EnsureCreated</c> stands in for the migrator here: InMemory has no schema to
/// migrate, and the migrations stay the source of truth for every real database.
/// </remarks>
public static class DemoDatabase
{
    /// <summary>
    /// Redis cache scopes owned by the services that read the database. They must
    /// be invalidated whenever the data is rebuilt: Redis outlives the API process,
    /// so without this a restarted demo would serve promotions cached from the
    /// previous, now discarded, database.
    /// </summary>
    private static readonly string[] CacheScopes = ["categories", "item-promotions", "store-settings"];

    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static Task InitializeAsync(IServiceProvider services, CancellationToken ct = default) =>
        RebuildAsync(services, "startup", ct);

    public static Task ResetAsync(IServiceProvider services, CancellationToken ct = default) =>
        RebuildAsync(services, "scheduled reset", ct);

    private static async Task RebuildAsync(
        IServiceProvider services, string reason, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);

        try
        {
            using var scope = services.CreateScope();
            var provider = scope.ServiceProvider;

            var logger = provider.GetRequiredService<ILoggerFactory>()
                .CreateLogger(typeof(DemoDatabase).FullName!);
            var context = provider.GetRequiredService<AppDbContext>();
            var storage = provider.GetRequiredService<IPromotionImageStorage>();

            // Collected before the wipe so the files written by the previous seed,
            // and anything visitors uploaded since, do not accumulate on disk.
            var images = await context.MediaAssets
                .Select(a => a.FilePath)
                .Concat(context.ItemPromotions.Select(p => p.ImagePath))
                .Distinct()
                .ToListAsync(ct);

            await context.Database.EnsureDeletedAsync(ct);
            await context.Database.EnsureCreatedAsync(ct);

            foreach (var image in images)
                storage.Delete(image);

            var summary = await DemoDataSeeder.SeedAsync(provider, ct);

            var cache = provider.GetRequiredService<RedisService>();
            foreach (var cacheScope in CacheScopes)
                await cache.InvalidateScopeAsync(cacheScope);

            // Open storefronts reload instead of showing promotions that no longer exist.
            await provider.GetRequiredService<IHubContext<PromotionsHub>>()
                .Clients.All.SendAsync("PromotionsChanged", ct);

            logger.LogInformation("Demo data rebuilt on {Reason}: {Summary}.", reason, summary);
        }
        finally
        {
            Gate.Release();
        }
    }
}

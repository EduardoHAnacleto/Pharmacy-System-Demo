using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Storefront.Api.Data;
using Storefront.Api.Services;

namespace Storefront.Api.Demo;

/// <summary>
/// Seeds the Portfolio demo and resets it without an empty window.
/// </summary>
/// <remarks>
/// Every rebuild follows the same order:
/// <list type="number">
/// <item>seed a new InMemory store, under the next generation's name, invisible
/// to requests;</item>
/// <item>switch the active store to it atomically (<see cref="DemoDatabaseState"/>);</item>
/// <item>only then invalidate the read cache's scopes, so no reply cached from
/// the previous store is served from the new one;</item>
/// <item>after a grace period, delete the previous store and its image files,
/// once requests that were still reading it have long finished.</item>
/// </list>
/// <c>EnsureCreated</c> stands in for the migrator: InMemory has no schema to
/// migrate, and the migrations stay the source of truth for real databases.
/// </remarks>
public static class DemoDatabase
{
    /// <summary>
    /// Cache scopes owned by the services that read the database. The in-process
    /// read cache (<see cref="IVersionedCache"/>) outlives every store
    /// generation, so they are invalidated after each swap.
    /// </summary>
    private static readonly string[] CacheScopes = ["categories", "item-promotions", "store-settings"];

    /// <summary>
    /// A request that resolved the old store just before the swap could write its
    /// result to the cache just after the invalidation. A second invalidation
    /// shortly afterwards clears anything such a straggler left behind.
    /// </summary>
    private static readonly TimeSpan SettleDelay = TimeSpan.FromSeconds(5);

    public static Task InitializeAsync(IServiceProvider services, CancellationToken ct = default) =>
        RebuildAsync(services, "startup", ct);

    public static Task ResetAsync(IServiceProvider services, CancellationToken ct = default) =>
        RebuildAsync(services, "scheduled reset", ct);

    /// <summary>
    /// A DI scope whose <c>AppDbContext</c> is bound to <paramref name="databaseName"/>
    /// rather than to the active store.
    /// </summary>
    internal static IServiceScope CreateScopeFor(IServiceProvider services, string databaseName)
    {
        var scope = services.CreateScope();
        scope.ServiceProvider.GetRequiredService<DemoDatabaseTarget>().Name = databaseName;
        return scope;
    }

    private static async Task RebuildAsync(
        IServiceProvider services, string reason, CancellationToken ct)
    {
        var state = services.GetRequiredService<DemoDatabaseState>();
        var logger = services.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(DemoDatabase).FullName!);

        await state.RebuildGate.WaitAsync(ct);

        try
        {
            var next = state.NextName();
            string summary;

            using (var scope = CreateScopeFor(services, next))
            {
                var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await context.Database.EnsureCreatedAsync(ct);
                summary = await DemoDataSeeder.SeedAsync(scope.ServiceProvider, ct);
            }

            var previous = state.Activate(next);

            // Open storefronts are not told: the storefront has no push channel
            // since SignalR was removed upstream. They show the new store on their
            // next load, and public reads cached at Cloudflare's edge expire
            // within a minute (s-maxage, see EdgeCaching.cs).
            await InvalidateCachesAsync(services);

            logger.LogInformation(
                "Demo data rebuilt on {Reason}: now serving {Database} ({Summary}).",
                reason, next, summary);

            if (previous != null)
                _ = RetireAsync(services, previous, logger);
        }
        finally
        {
            state.RebuildGate.Release();
        }
    }

    /// <summary>
    /// Deletes a replaced store and the images it referenced, after the grace
    /// period. Runs in the background; cancelled when the host stops.
    /// </summary>
    private static async Task RetireAsync(IServiceProvider services, string databaseName, ILogger logger)
    {
        var options = services.GetRequiredService<IOptions<DemoOptions>>().Value;
        var stopping = services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
        var grace = TimeSpan.FromSeconds(Math.Max(0, options.RetireAfterSeconds));
        var settle = grace < SettleDelay ? grace : SettleDelay;

        try
        {
            await Task.Delay(settle, stopping);
            await InvalidateCachesAsync(services);

            await Task.Delay(grace - settle, stopping);

            using var scope = CreateScopeFor(services, databaseName);
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var storage = scope.ServiceProvider.GetRequiredService<IPromotionImageStorage>();

            // Including anything visitors uploaded while this store was active.
            var images = await context.MediaAssets
                .Select(a => a.FilePath)
                .Concat(context.ItemPromotions.Select(p => p.ImagePath))
                .Distinct()
                .ToListAsync(stopping);

            await context.Database.EnsureDeletedAsync(stopping);

            foreach (var image in images)
                await storage.DeleteAsync(image, stopping);

            logger.LogInformation(
                "Retired demo store {Database} and {Count} image files.", databaseName, images.Count);
        }
        catch (OperationCanceledException)
        {
            // Host shutting down: the process, and every store with it, is going away.
        }
        catch (Exception ex)
        {
            // Only costs memory until the next restart; never worth crashing over.
            logger.LogError(ex, "Could not retire demo store {Database}.", databaseName);
        }
    }

    private static async Task InvalidateCachesAsync(IServiceProvider services)
    {
        var cache = services.GetRequiredService<IVersionedCache>();

        foreach (var scope in CacheScopes)
            await cache.InvalidateScopeAsync(scope);
    }
}

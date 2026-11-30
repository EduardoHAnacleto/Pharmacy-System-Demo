using Storefront.Api.Services;
using Xunit;

namespace Storefront.Api.Tests.Unit;

/// <summary>
/// The in-process cache that replaced Redis keeps ADR 0006's contract.
/// </summary>
public class MemoryVersionedCacheTests
{
    private sealed class Box
    {
        public int Value { get; set; }
    }

    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task ServesTheCachedValue_WithoutCallingTheFactoryAgain()
    {
        using var cache = new MemoryVersionedCache();
        var calls = 0;

        Task<Box> Factory()
        {
            calls++;
            return Task.FromResult(new Box { Value = 42 });
        }

        await cache.GetOrSetAsync("scope", "key", Ttl, Factory);
        var second = await cache.GetOrSetAsync("scope", "key", Ttl, Factory);

        Assert.Equal(1, calls);
        Assert.Equal(42, second.Value);
    }

    [Fact]
    public async Task InvalidatingAScope_MakesItsEntriesUnreachable_AndLeavesOthersAlone()
    {
        // What makes a new promotion appear on the very next read.
        using var cache = new MemoryVersionedCache();

        await cache.GetOrSetAsync("promotions", "list", Ttl, () => Task.FromResult(new Box { Value = 1 }));
        await cache.GetOrSetAsync("settings", "current", Ttl, () => Task.FromResult(new Box { Value = 7 }));

        await cache.InvalidateScopeAsync("promotions");

        var promotions = await cache.GetOrSetAsync(
            "promotions", "list", Ttl, () => Task.FromResult(new Box { Value = 2 }));
        var settings = await cache.GetOrSetAsync(
            "settings", "current", Ttl, () => Task.FromResult(new Box { Value = 99 }));

        Assert.Equal(2, promotions.Value);
        Assert.Equal(7, settings.Value);
    }

    [Fact]
    public async Task EveryHitIsAFreshCopy()
    {
        // Redis handed back a newly deserialised object each time. A memory cache
        // that returned the stored instance would let one caller's change to its
        // response leak into every response after it.
        using var cache = new MemoryVersionedCache();

        await cache.GetOrSetAsync("scope", "key", Ttl, () => Task.FromResult(new Box { Value = 1 }));

        var first = await cache.GetOrSetAsync("scope", "key", Ttl, () => Task.FromResult(new Box()));
        first.Value = 500;

        var second = await cache.GetOrSetAsync("scope", "key", Ttl, () => Task.FromResult(new Box()));

        Assert.Equal(1, second.Value);
        Assert.NotSame(first, second);
    }

    [Fact]
    public async Task ANullResultIsNotCached()
    {
        // As with Redis: "not found" is asked again rather than remembered.
        using var cache = new MemoryVersionedCache();
        var calls = 0;

        Task<Box?> Factory()
        {
            calls++;
            return Task.FromResult<Box?>(null);
        }

        await cache.GetOrSetAsync("scope", "missing", Ttl, Factory);
        await cache.GetOrSetAsync("scope", "missing", Ttl, Factory);

        Assert.Equal(2, calls);
    }
}

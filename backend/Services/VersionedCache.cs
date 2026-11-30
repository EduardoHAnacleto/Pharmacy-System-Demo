using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace Storefront.Api.Services;

/// <summary>
/// Read-through cache with scope-versioned keys (ADR 0006).
/// </summary>
public interface IVersionedCache
{
    /// <summary>
    /// Returns the cached value for <paramref name="key"/> inside
    /// <paramref name="scope"/>, invoking <paramref name="factory"/> on a miss.
    /// </summary>
    Task<T> GetOrSetAsync<T>(string scope, string key, TimeSpan ttl, Func<Task<T>> factory);

    /// <summary>Makes every cached entry in <paramref name="scope"/> unreachable, in O(1).</summary>
    Task InvalidateScopeAsync(string scope);
}

/// <summary>
/// <see cref="IVersionedCache"/> held in the API's own memory.
/// </summary>
/// <remarks>
/// Replaced Redis (ADR 0009). Cloudflare now caches the public reads at the edge,
/// so the origin sees roughly one request per URL per edge location per minute,
/// and the EC2 host runs a single API instance: there is no second process to
/// share a cache with. One container fewer, and its memory goes to MySQL.
/// <para>
/// The contract is unchanged on purpose: a counter per scope, the counter in
/// every key, invalidation as an O(1) increment, orphans left to expire on their
/// TTL. Entries are also stored serialised and deserialised on every hit, as
/// Redis returned them. Handing out the cached object itself would let one
/// caller's mutation leak into every later response.
/// </para>
/// </remarks>
public sealed class MemoryVersionedCache : IVersionedCache, IDisposable
{
    /// <summary>
    /// Ceiling on cached bytes. Entries are serialised JSON, so this is a real
    /// byte count; past it the cache evicts instead of growing into the memory
    /// a small instance needs for MySQL.
    /// </summary>
    private const long SizeLimitBytes = 64L * 1024 * 1024;

    // A private instance, not the shared IMemoryCache: a size limit obliges
    // every writer to declare a size, and the framework's own users of the
    // shared cache do not.
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = SizeLimitBytes });

    private readonly ConcurrentDictionary<string, long> _versions = new(StringComparer.Ordinal);

    public async Task<T> GetOrSetAsync<T>(
        string scope, string key, TimeSpan ttl, Func<Task<T>> factory)
    {
        var versionedKey = $"{scope}:v{VersionOf(scope)}:{key}";

        if (_cache.TryGetValue(versionedKey, out byte[]? cached) && cached != null)
            return JsonSerializer.Deserialize<T>(cached)!;

        var value = await factory();

        // A null is not cached, as before: Redis stored "null", read it back as
        // a miss and queried again.
        if (value != null)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(value);

            _cache.Set(versionedKey, bytes, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = ttl,
                Size = bytes.Length,
            });
        }

        return value;
    }

    public Task InvalidateScopeAsync(string scope)
    {
        // A write racing a read can still store a value under the old version;
        // nothing ever asks for that key again, and it expires on its own.
        _versions.AddOrUpdate(scope, 1, (_, version) => version + 1);

        return Task.CompletedTask;
    }

    private long VersionOf(string scope) =>
        _versions.TryGetValue(scope, out var version) ? version : 0;

    public void Dispose() => _cache.Dispose();
}

using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace Storefront.Api.Demo;

/// <summary>
/// Which InMemory store the demo is serving from.
/// </summary>
/// <remarks>
/// A reset never empties the store visitors are reading. It seeds a brand-new
/// store under the next generation's name and then switches
/// <see cref="ActiveName"/> to it in one atomic write. Each request resolves its
/// <c>DbContext</c> once, so it sees either the old store or the new one, whole,
/// and requests that started on the old store finish there undisturbed.
/// </remarks>
public sealed class DemoDatabaseState
{
    private readonly string _prefix;
    private string? _activeName;
    private int _generation;

    public DemoDatabaseState(IOptions<DemoOptions> options)
    {
        _prefix = options.Value.DatabaseName;
    }

    /// <summary>
    /// Holds every generation's store. Shared explicitly so a context created
    /// anywhere in the app reaches the same stores by name.
    /// </summary>
    public InMemoryDatabaseRoot Root { get; } = new();

    /// <summary>The store new requests use. Empty placeholder until the first seed.</summary>
    public string ActiveName => Volatile.Read(ref _activeName) ?? $"{_prefix}-pending";

    /// <summary>False until the first complete seed has been activated.</summary>
    public bool IsSeeded => Volatile.Read(ref _activeName) != null;

    /// <summary>Serialises rebuilds; reads are never blocked by it.</summary>
    internal SemaphoreSlim RebuildGate { get; } = new(1, 1);

    internal string NextName() => $"{_prefix}-{Interlocked.Increment(ref _generation)}";

    /// <summary>Makes <paramref name="name"/> the active store.</summary>
    /// <returns>The store that was active before, if any.</returns>
    internal string? Activate(string name) => Interlocked.Exchange(ref _activeName, name);
}

/// <summary>
/// Pins the <c>DbContext</c> of one DI scope to a specific store instead of the
/// active one: how a new generation is seeded before it is visible, and how a
/// retired one is cleaned up.
/// </summary>
public sealed class DemoDatabaseTarget
{
    public string? Name { get; set; }
}

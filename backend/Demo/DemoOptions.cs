namespace Storefront.Api.Demo;

/// <summary>
/// Settings for the Portfolio demo, bound from the <c>Demo</c> section.
/// </summary>
public class DemoOptions
{
    public const string SectionName = "Demo";

    /// <summary>
    /// How often the demo data is wiped and reseeded. Visitors share one admin
    /// account, so anything they change is undone at the next reset.
    /// </summary>
    public int ResetIntervalHours { get; set; } = 6;

    /// <summary>
    /// Credentials of the seeded admin account. Public on purpose: they are shown
    /// on the demo's sign-in screen and in the README.
    /// </summary>
    public string AdminUsername { get; set; } = "demo";

    public string AdminPassword { get; set; } = "portfolio-demo";

    /// <summary>Name of the EF Core InMemory store.</summary>
    public string DatabaseName { get; set; } = "pharmacy-demo";
}

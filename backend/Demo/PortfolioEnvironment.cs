namespace Storefront.Api.Demo;

/// <summary>
/// The <c>Portfolio</c> hosting environment: a self-contained public demo.
/// </summary>
/// <remarks>
/// Selected with <c>ASPNETCORE_ENVIRONMENT=Portfolio</c>. It swaps MySQL for EF
/// Core InMemory, seeds a fictional shop, and resets it on a timer, so the app can
/// be embedded in a portfolio without a database server or a migrator. Every other
/// environment is untouched by this profile.
/// </remarks>
public static class PortfolioEnvironment
{
    public const string Name = "Portfolio";

    public static bool IsPortfolio(this IHostEnvironment environment) =>
        environment.IsEnvironment(Name);
}

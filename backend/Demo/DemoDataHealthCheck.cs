using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Storefront.Api.Demo;

/// <summary>
/// Readiness gate: the demo is not ready until its first seed is active.
/// </summary>
/// <remarks>
/// Startup seeds before the server starts listening, so today nothing can reach
/// an empty store. This check keeps that true if seeding ever moves off the
/// startup path, so a healthcheck or load balancer never routes to an empty shop.
/// </remarks>
public sealed class DemoDataHealthCheck : IHealthCheck
{
    private readonly DemoDatabaseState _state;

    public DemoDataHealthCheck(DemoDatabaseState state) => _state = state;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(_state.IsSeeded
            ? HealthCheckResult.Healthy($"Serving {_state.ActiveName}.")
            : HealthCheckResult.Unhealthy("Demo data is still being seeded."));
}

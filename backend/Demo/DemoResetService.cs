using Microsoft.Extensions.Options;

namespace Storefront.Api.Demo;

/// <summary>
/// Wipes and reseeds the demo every <see cref="DemoOptions.ResetIntervalHours"/>.
/// </summary>
/// <remarks>
/// Every visitor signs in as the same admin, so edits, uploads and test orders are
/// visible to the next visitor until this runs. Registered only in the Portfolio
/// environment.
/// </remarks>
public class DemoResetService : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly DemoOptions _options;
    private readonly ILogger<DemoResetService> _logger;

    public DemoResetService(
        IServiceProvider services, IOptions<DemoOptions> options, ILogger<DemoResetService> logger)
    {
        _services = services;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_options.ResetIntervalHours <= 0)
        {
            _logger.LogInformation("Demo:ResetIntervalHours is not positive; scheduled resets are off.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromHours(_options.ResetIntervalHours));

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await DemoDatabase.ResetAsync(_services, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A failed reset leaves the previous data in place; the next tick
                    // tries again rather than taking the API down.
                    _logger.LogError(ex, "Scheduled demo reset failed.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Host shutting down.
        }
    }
}

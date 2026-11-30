using Microsoft.EntityFrameworkCore;
using Storefront.Api.Data;
using Storefront.Api.Models;

namespace Storefront.Api.Services
{
    /// <summary>
    /// Periodically checks that every media asset's file is still in storage, and
    /// keeps <see cref="MediaAsset.IsMissing"/> in step with what it finds.
    /// </summary>
    /// <remarks>
    /// The flag used to be set once, by the startup backfill, for files lost
    /// before the uploads volume existed. With the images in R2 an object can
    /// disappear without the API hearing of it - a hand cleanup of the bucket, a
    /// lifecycle rule - and the admin's "sem imagem" alert stayed silent while
    /// the storefront showed a broken image. This finds those, and clears the
    /// flag again when a file comes back, as after a bucket restored from a copy.
    /// <para>
    /// One HEAD request per asset per run. At the default of every six hours, a
    /// thousand images is about 120 thousand requests a month - inside R2's free
    /// ten million.
    /// </para>
    /// </remarks>
    public class MediaAuditService : BackgroundService
    {
        public const string IntervalSetting = "Media:AuditIntervalHours";

        private const double DefaultIntervalHours = 6;

        // PeriodicTimer cannot wait longer than about 49 days.
        private const double MaxIntervalHours = 24 * 30;

        private readonly IServiceProvider _services;
        private readonly ILogger<MediaAuditService> _logger;
        private readonly TimeSpan? _interval;

        public MediaAuditService(
            IServiceProvider services, IConfiguration configuration, ILogger<MediaAuditService> logger)
        {
            _services = services;
            _logger = logger;

            // Zero or less turns the audit off: the integration tests run it by
            // hand, so it cannot flip a flag in the middle of one.
            var hours = configuration.GetValue<double?>(IntervalSetting) ?? DefaultIntervalHours;
            _interval = hours > 0 ? TimeSpan.FromHours(Math.Min(hours, MaxIntervalHours)) : null;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (_interval is not { } interval)
                return;

            using var timer = new PeriodicTimer(interval);

            do
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    // A bucket that does not answer is not a reason to stop the API.
                    // That includes the SDK's own timeouts, which arrive as a
                    // TaskCanceledException: only shutdown ends the loop.
                    _logger.LogError(ex, "Media audit failed; no image flags were changed.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }

        internal async Task RunOnceAsync(CancellationToken ct)
        {
            using var scope = _services.CreateScope();

            await AuditAsync(
                scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                scope.ServiceProvider.GetRequiredService<IPromotionImageStorage>(),
                scope.ServiceProvider.GetRequiredService<IVersionedCache>(),
                _logger,
                ct);
        }

        internal static async Task<MediaAuditResult> AuditAsync(
            AppDbContext context,
            IPromotionImageStorage storage,
            IVersionedCache cache,
            ILogger logger,
            CancellationToken ct)
        {
            var assets = await context.MediaAssets
                .AsNoTracking()
                .OrderBy(a => a.Id)
                .Select(a => new { a.Id, a.FilePath, a.IsMissing })
                .ToListAsync(ct);

            // Every answer first, every write after: a bucket that stops answering
            // halfway throws out of here having changed nothing, rather than
            // leaving half the images flagged and the other half not.
            var changes = new List<(int Id, string FilePath, bool Missing)>();

            foreach (var asset in assets)
            {
                var present = await storage.ExistsAsync(asset.FilePath, ct);

                if (present == asset.IsMissing)
                    changes.Add((asset.Id, asset.FilePath, !present));
            }

            var lost = 0;
            var found = 0;

            foreach (var (id, filePath, missing) in changes)
            {
                // Only while the row still names the file that was checked: an
                // identical upload may have restored it under a new key meanwhile.
                var updated = await context.MediaAssets
                    .Where(a => a.Id == id && a.FilePath == filePath)
                    .ExecuteUpdateAsync(s => s.SetProperty(a => a.IsMissing, missing), ct);

                if (updated == 0)
                    continue;

                if (missing)
                {
                    lost++;
                    logger.LogWarning(
                        "Media asset {AssetId} has lost its file {FilePath}; flagged as missing. "
                        + "Uploading the same image again restores it.",
                        id, filePath);
                }
                else
                {
                    found++;
                    logger.LogInformation("Media asset {AssetId} has its file {FilePath} again.", id, filePath);
                }
            }

            // ImageMissing is part of every cached promotion.
            if (lost + found > 0)
                await cache.InvalidateScopeAsync(PromotionService.PromotionScope);

            return new MediaAuditResult(assets.Count, lost, found);
        }
    }

    /// <summary>What one audit run looked at and changed.</summary>
    internal sealed record MediaAuditResult(int Checked, int Lost, int Found);
}

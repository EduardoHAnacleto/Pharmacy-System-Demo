using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Storefront.Api.Data;
using Storefront.Api.Models;
using Storefront.Api.Services;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// The background work: the hourly sweep, and the media backfill that runs at
/// startup for promotions older than the media library.
/// </summary>
[Collection(ApiCollection.Name)]
public class MaintenanceTests
{
    private readonly ApiFixture _fixture;

    public MaintenanceTests(ApiFixture fixture) => _fixture = fixture;

    private PromotionMaintenanceService Sweeper() =>
        new(_fixture.Services, NullLogger<PromotionMaintenanceService>.Instance);

    // ===============================
    // STATUS TRANSITIONS
    // ===============================

    [SkippableFact]
    public async Task TheSweep_WritesDownWhatTheClockDid()
    {
        // Expiry is a query filter, so without the sweep the fact of a promotion
        // starting or ending was never recorded anywhere.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var ending = await TestData.CreatePromotionAsync(admin, TestData.Unique("Vai expirar"));
        var starting = await TestData.CreatePromotionAsync(
            admin, TestData.Unique("Vai comecar"),
            dateStart: DateTime.UtcNow.AddDays(5).ToString("o"),
            dateEnd: DateTime.UtcNow.AddDays(9).ToString("o"));

        Assert.Equal(PromotionStatus.Scheduled, starting.Status);

        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Two days back, not one: the end's whole day counts, and "yesterday"
            // in UTC can still be today on the shop's clock.
            await db.ItemPromotions.Where(p => p.Id == ending.Id).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.DateStart, DateTime.UtcNow.AddDays(-9))
                .SetProperty(p => p.DateEnd, DateTime.UtcNow.AddDays(-2)));

            await db.ItemPromotions.Where(p => p.Id == starting.Id).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.DateStart, DateTime.UtcNow.AddDays(-1)));
        }

        await Sweeper().RunOnceAsync(CancellationToken.None);

        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            Assert.Equal(PromotionStatus.Expired, await StatusOf(db, ending.Id));
            Assert.Equal(PromotionStatus.Active, await StatusOf(db, starting.Id));

            // A null actor: nobody did this, the window closed.
            Assert.True(await db.PromotionStatusHistory.AnyAsync(h =>
                h.PromotionId == ending.Id && h.ToStatus == PromotionStatus.Expired
                && h.Reason == "window" && h.ChangedByUserId == null));
        }
    }

    [SkippableFact]
    public async Task TheSweep_KeepsALastDayOn_AndReopensOneTheOldRuleClosedEarly()
    {
        // Under the old rule the sweep expired a promotion as its last day began.
        // Rows it closed that way are still Expired with that day ahead of them:
        // they reopen, and one ending today is left alone until tomorrow.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var (_, today) = await TestData.ShopTodayAsync(_fixture);
        var window = (Start: TestData.Day(today.AddDays(-4)), End: TestData.Day(today));

        var closedEarly = await TestData.CreatePromotionAsync(
            admin, TestData.Unique("Fechada cedo"), dateStart: window.Start, dateEnd: window.End);
        var lastDay = await TestData.CreatePromotionAsync(
            admin, TestData.Unique("Hoje acaba"), dateStart: window.Start, dateEnd: window.End);
        var longGone = await TestData.CreatePromotionAsync(
            admin, TestData.Unique("Ja era"), dateStart: TestData.Day(today.AddDays(-9)),
            dateEnd: TestData.Day(today.AddDays(-2)));

        Assert.Equal(PromotionStatus.Active, lastDay.Status);
        Assert.Equal(PromotionStatus.Expired, longGone.Status);

        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.ItemPromotions.Where(p => p.Id == closedEarly.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PromotionStatus.Expired));
        }

        await Sweeper().RunOnceAsync(CancellationToken.None);

        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            Assert.Equal(PromotionStatus.Active, await StatusOf(db, closedEarly.Id));
            Assert.Equal(PromotionStatus.Active, await StatusOf(db, lastDay.Id));
            Assert.Equal(PromotionStatus.Expired, await StatusOf(db, longGone.Id));

            // Written down like any other move the clock makes.
            Assert.True(await db.PromotionStatusHistory.AnyAsync(h =>
                h.PromotionId == closedEarly.Id && h.FromStatus == PromotionStatus.Expired
                && h.ToStatus == PromotionStatus.Active && h.Reason == "window"));
            Assert.False(await db.PromotionStatusHistory.AnyAsync(h =>
                h.PromotionId == lastDay.Id && h.Reason == "window"));
        }
    }

    private static Task<string> StatusOf(AppDbContext db, int id) =>
        db.ItemPromotions.Where(p => p.Id == id).Select(p => p.Status).SingleAsync();

    // ===============================
    // ANALYTICS ROLLUP
    // ===============================

    [SkippableFact]
    public async Task TheSweep_RollsUpCompleteDays_IdempotentlyAndThenForgetsTheRawEvents()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        var yesterday = DateTime.UtcNow.Date.AddDays(-1).AddHours(10);
        var longAgo = DateTime.UtcNow.Date.AddDays(-200).AddHours(10);
        var eventType = $"t{Guid.NewGuid():N}"[..20];

        await AddEventsAsync(
            (eventType, yesterday, "s1"),
            (eventType, yesterday, "s1"),
            (eventType, yesterday, "s2"),
            (eventType, longAgo, "s3"));

        await Sweeper().RunOnceAsync(CancellationToken.None);

        // Re-running must update, not duplicate: the sweep can run twice a day.
        await AddEventsAsync((eventType, yesterday, "s3"));
        await Sweeper().RunOnceAsync(CancellationToken.None);

        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var day = DateOnly.FromDateTime(yesterday);
        var rolled = await db.AnalyticsDaily.SingleAsync(d => d.StatDate == day && d.EventType == eventType);

        Assert.Equal(4, rolled.EventCount);
        Assert.Equal(3, rolled.UniqueSessions);

        // Past retention the raw rows - and the session keys linking events -
        // stop existing; the daily aggregate is what remains.
        Assert.False(await db.AnalyticsEvents.AnyAsync(e => e.EventType == eventType && e.OccurredAt < DateTime.UtcNow.AddDays(-100)));
        Assert.True(await db.AnalyticsDaily.AnyAsync(d => d.StatDate == DateOnly.FromDateTime(longAgo) && d.EventType == eventType));
    }

    private async Task AddEventsAsync(params (string Type, DateTime At, string Session)[] events)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        db.AnalyticsEvents.AddRange(events.Select(e => new AnalyticsEvent
        {
            EventType = e.Type,
            OccurredAt = e.At,
            SessionKey = e.Session,
        }));

        await db.SaveChangesAsync();
    }

    // ===============================
    // RESILIENCE
    // ===============================

    [SkippableFact]
    public async Task AFailedSweep_IsLogged_AndCancellationEndsTheLoop()
    {
        // A failed sweep must never take the API down with it.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        using var broken = new PromotionMaintenanceService(
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<PromotionMaintenanceService>.Instance);

        await broken.StartAsync(CancellationToken.None);
        await broken.StopAsync(CancellationToken.None);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        using var stopped = Sweeper();
        await stopped.StartAsync(cancelled.Token);
        await stopped.ExecuteTask!;

        Assert.True(stopped.ExecuteTask!.IsCompletedSuccessfully);
    }

    // ===============================
    // MEDIA BACKFILL
    // ===============================

    [SkippableFact]
    public async Task TheBackfill_LinksLegacyPromotionsToAssets_AndFlagsLostFiles()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var onDisk = await TestData.CreatePromotionAsync(admin, TestData.Unique("Legado em disco"));
        var sameFile = await TestData.CreatePromotionAsync(admin, TestData.Unique("Legado repetido"));
        var lost = await TestData.CreatePromotionAsync(admin, TestData.Unique("Legado perdido"));
        var lostToo = await TestData.CreatePromotionAsync(admin, TestData.Unique("Legado perdido 2"));

        // A file with no asset row: written as the uploads of old releases were.
        string newFile;
        using (var scope = _fixture.Services.CreateScope())
        {
            var storage = scope.ServiceProvider.GetRequiredService<IPromotionImageStorage>();
            newFile = await storage.WriteAsync(TestData.UniquePng(), ".webp");
        }

        var lostPath = $"/images/promotions/{Guid.NewGuid()}.png";

        // Before the media library, promotions held only a path.
        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            await db.ItemPromotions.Where(p => p.Id == onDisk.Id).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.MediaAssetId, (int?)null).SetProperty(p => p.ImagePath, newFile));
            await db.ItemPromotions.Where(p => p.Id == sameFile.Id).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.MediaAssetId, (int?)null).SetProperty(p => p.ImagePath, newFile));
            await db.ItemPromotions.Where(p => p.Id == lost.Id || p.Id == lostToo.Id).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.MediaAssetId, (int?)null).SetProperty(p => p.ImagePath, lostPath));
        }

        await MediaBackfillService.RunAsync(_fixture.Services);

        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var linked = await db.ItemPromotions
                .Where(p => p.Id == onDisk.Id || p.Id == sameFile.Id || p.Id == lost.Id || p.Id == lostToo.Id)
                .Include(p => p.MediaAsset)
                .ToDictionaryAsync(p => p.Id);

            // Same bytes, one asset; its type from the extension on disk.
            Assert.Equal(linked[onDisk.Id].MediaAssetId, linked[sameFile.Id].MediaAssetId);
            Assert.Equal("image/webp", linked[onDisk.Id].MediaAsset!.MimeType);
            Assert.False(linked[onDisk.Id].MediaAsset!.IsMissing);

            // A lost file becomes a flagged placeholder - one per path, however
            // many promotions point at it.
            Assert.True(linked[lost.Id].MediaAsset!.IsMissing);
            Assert.Equal(linked[lost.Id].MediaAssetId, linked[lostToo.Id].MediaAssetId);
        }
    }

    [SkippableFact]
    public async Task ABackfillThatCannotRun_DoesNotStopTheApi()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        var services = new ServiceCollection().AddLogging().BuildServiceProvider();

        // No database registered at all: logged, not thrown.
        await MediaBackfillService.RunAsync(services);
    }
}

using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Storefront.Api.Data;
using Storefront.Api.DTOs.Analytics;
using Storefront.Api.DTOs.ItemPromotion;
using Storefront.Api.Models;
using Storefront.Api.Services;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// The periodic check that every image file is still in storage.
/// </summary>
/// <remarks>
/// The fixture turns the background loop off, so these run the audit by hand:
/// it reads every asset in the shared database, and a run at an unplanned
/// moment could clear a flag another test had just set.
/// </remarks>
[Collection(ApiCollection.Name)]
public class MediaAuditTests
{
    private readonly ApiFixture _fixture;

    public MediaAuditTests(ApiFixture fixture) => _fixture = fixture;

    // ===============================
    // WHAT IT FINDS
    // ===============================

    [SkippableFact]
    public async Task AFileThatLeftStorage_IsFlagged_AndTheAdminIsTold()
    {
        // An object deleted from the bucket by hand: nothing told the API, so the
        // "sem imagem" alert stayed silent while the storefront showed a broken image.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var promotion = await TestData.CreatePromotionAsync(
            admin, TestData.Unique("Some do bucket"), image: TestData.UniquePng());

        // Warm the read cache: the flag reaching the admin then proves the audit
        // dropped the cached copy, not just that nothing was cached.
        Assert.False((await GetAsync(admin, promotion.Id)).ImageMissing);

        await DeleteFileOfAsync(promotion.Id);

        var first = await AuditAsync();

        Assert.True(first.Lost >= 1);
        Assert.True((await AssetOfAsync(promotion.Id)).IsMissing);
        Assert.True((await GetAsync(admin, promotion.Id)).ImageMissing);

        var alerts = await admin.GetFromJsonAsync<List<OperationalAlertDto>>("/api/v1/analytics/alerts");
        Assert.Contains(alerts!, a => a.Kind == "missing-image");

        // A second run has nothing new to say.
        var second = await AuditAsync();
        Assert.Equal((0, 0), (second.Lost, second.Found));
    }

    [SkippableFact]
    public async Task AFlaggedFileThatIsThere_IsClearedAgain()
    {
        // A bucket restored from a copy: the images are back, and so must the
        // promotions be, without anyone re-uploading them.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var promotion = await TestData.CreatePromotionAsync(
            admin, TestData.Unique("Voltou ao bucket"), image: TestData.UniquePng());

        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var assetId = await db.ItemPromotions.Where(p => p.Id == promotion.Id).Select(p => p.MediaAssetId).SingleAsync();
            await db.MediaAssets.Where(a => a.Id == assetId).ExecuteUpdateAsync(s => s.SetProperty(a => a.IsMissing, true));
        }

        var result = await AuditAsync();

        Assert.True(result.Found >= 1);
        Assert.False((await AssetOfAsync(promotion.Id)).IsMissing);
        Assert.False((await GetAsync(admin, promotion.Id)).ImageMissing);
    }

    // ===============================
    // WHAT IT MUST NOT DO
    // ===============================

    [SkippableFact]
    public async Task AStorageThatStopsAnsweringHalfway_ChangesNothing()
    {
        // Half a run must not leave half the images flagged: an outage of the
        // bucket is not a loss of its contents.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var gone = await TestData.CreatePromotionAsync(admin, TestData.Unique("Pendente"), image: TestData.UniquePng());
        var later = await TestData.CreatePromotionAsync(admin, TestData.Unique("Sem resposta"), image: TestData.UniquePng());

        await DeleteFileOfAsync(gone.Id);
        var unanswered = (await AssetOfAsync(later.Id)).FilePath;

        var before = await FlagsAsync();

        using var scope = _fixture.Services.CreateScope();
        var real = scope.ServiceProvider.GetRequiredService<IPromotionImageStorage>();

        // Assets are checked in id order, so the lost file has been seen - and a
        // change is pending - by the time the bucket stops answering.
        var flaky = new ScriptedStorage(real, (path, ct) =>
            path == unanswered
                ? throw new HttpRequestException("The bucket did not answer.")
                : real.ExistsAsync(path, ct));

        await Assert.ThrowsAsync<HttpRequestException>(() => AuditAsync(flaky));

        Assert.Equal(before, await FlagsAsync());
    }

    [SkippableFact]
    public async Task AFileRestoredByAnUploadDuringTheRun_IsNotFlagged()
    {
        // The audit checks the old key, finds it gone, and meanwhile an identical
        // upload writes the file back under a new key. Flagging the row then would
        // mark a working image as lost until the next run.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var artwork = TestData.UniquePng();
        var promotion = await TestData.CreatePromotionAsync(admin, TestData.Unique("Restaurada no meio"), image: artwork);
        var lostPath = await DeleteFileOfAsync(promotion.Id);
        var assetId = (await AssetOfAsync(promotion.Id)).Id;

        using var scope = _fixture.Services.CreateScope();
        var real = scope.ServiceProvider.GetRequiredService<IPromotionImageStorage>();
        string? restoredPath = null;

        var racing = new ScriptedStorage(real, async (path, ct) =>
        {
            if (path != lostPath)
                return await real.ExistsAsync(path, ct);

            // What MediaAssetService does when the same bytes arrive.
            restoredPath = await real.WriteAsync(artwork, ".png", ct);

            using var other = _fixture.Services.CreateScope();
            var db = other.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.MediaAssets.Where(a => a.Id == assetId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.FilePath, restoredPath), ct);

            return false;
        });

        await AuditAsync(racing);

        var asset = await AssetOfAsync(promotion.Id);
        Assert.Equal(restoredPath, asset.FilePath);
        Assert.False(asset.IsMissing);
    }

    // ===============================
    // THE LOOP
    // ===============================

    [Fact]
    public async Task TheLoop_LogsAFailedRunAndKeepsGoing_AndCanBeTurnedOff()
    {
        var nothing = new ServiceCollection().BuildServiceProvider();

        // No database registered: the run fails, is logged, and the loop waits for
        // its next tick instead of taking the host down.
        var logger = new RecordingLogger();
        using var failing = new MediaAuditService(nothing, Interval("1"), logger);
        await failing.StartAsync(CancellationToken.None);

        for (var i = 0; i < 100 && logger.Errors == 0; i++)
            await Task.Delay(20);

        Assert.Equal(1, logger.Errors);
        Assert.False(failing.ExecuteTask!.IsCompleted);

        await failing.StopAsync(CancellationToken.None);
        Assert.False(failing.ExecuteTask!.IsFaulted);

        // Zero turns it off: the loop ends at once and never runs.
        var silent = new RecordingLogger();
        using var off = new MediaAuditService(nothing, Interval("0"), silent);
        await off.StartAsync(CancellationToken.None);

        Assert.True(off.ExecuteTask!.IsCompletedSuccessfully);
        Assert.Equal(0, silent.Errors);

        // Longer than PeriodicTimer can wait: capped, not a crash at startup.
        using var yearly = new MediaAuditService(nothing, Interval("100000"), NullLogger<MediaAuditService>.Instance);
        await yearly.StartAsync(CancellationToken.None);
        await yearly.StopAsync(CancellationToken.None);

        Assert.False(yearly.ExecuteTask!.IsFaulted);
    }

    // ===============================
    // HELPERS
    // ===============================

    private async Task<MediaAuditResult> AuditAsync(IPromotionImageStorage? storage = null)
    {
        using var scope = _fixture.Services.CreateScope();
        var services = scope.ServiceProvider;

        return await MediaAuditService.AuditAsync(
            services.GetRequiredService<AppDbContext>(),
            storage ?? services.GetRequiredService<IPromotionImageStorage>(),
            services.GetRequiredService<IVersionedCache>(),
            NullLogger.Instance,
            CancellationToken.None);
    }

    private async Task<MediaAsset> AssetOfAsync(int promotionId)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await db.ItemPromotions.AsNoTracking()
            .Where(p => p.Id == promotionId)
            .Select(p => p.MediaAsset!)
            .SingleAsync();
    }

    /// <summary>Deletes a promotion's file behind the API's back; returns its path.</summary>
    private async Task<string> DeleteFileOfAsync(int promotionId)
    {
        var path = (await AssetOfAsync(promotionId)).FilePath;

        using var scope = _fixture.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IPromotionImageStorage>().DeleteAsync(path);

        return path;
    }

    private async Task<Dictionary<int, bool>> FlagsAsync()
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await db.MediaAssets.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.IsMissing);
    }

    private static async Task<ItemPromotionResponseDto> GetAsync(HttpClient admin, int id) =>
        (await admin.GetFromJsonAsync<ItemPromotionResponseDto>($"/api/v1/item-promotions/{id}"))!;

    private static IConfiguration Interval(string hours) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [MediaAuditService.IntervalSetting] = hours })
            .Build();

    /// <summary>Real storage, except for the answer to "is this file there?".</summary>
    private sealed class ScriptedStorage(
        IPromotionImageStorage inner, Func<string?, CancellationToken, Task<bool>> exists) : IPromotionImageStorage
    {
        public Task<string> WriteAsync(byte[] content, string extension, CancellationToken ct = default) =>
            inner.WriteAsync(content, extension, ct);

        public Task<bool> ExistsAsync(string? imagePath, CancellationToken ct = default) => exists(imagePath, ct);

        public Task<byte[]?> ReadAsync(string? imagePath, CancellationToken ct = default) =>
            inner.ReadAsync(imagePath, ct);

        public Task DeleteAsync(string? imagePath, CancellationToken ct = default) =>
            inner.DeleteAsync(imagePath, ct);
    }

    private sealed class RecordingLogger : ILogger<MediaAuditService>
    {
        private int _errors;

        public int Errors => Volatile.Read(ref _errors);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
                Interlocked.Increment(ref _errors);
        }
    }
}

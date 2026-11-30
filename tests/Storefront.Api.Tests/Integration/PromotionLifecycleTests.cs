using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Storefront.Api.Data;
using Storefront.Api.DTOs;
using Storefront.Api.DTOs.Analytics;
using Storefront.Api.DTOs.ItemPromotion;
using Storefront.Api.Models;
using Storefront.Api.Services;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// The admin's life with a promotion past "create": edit, archive, reactivate,
/// history - and every way each of those has to be refused.
/// </summary>
[Collection(ApiCollection.Name)]
public class PromotionLifecycleTests
{
    private readonly ApiFixture _fixture;

    public PromotionLifecycleTests(ApiFixture fixture) => _fixture = fixture;

    private static string Iso(DateTime value) => value.ToString("o", CultureInfo.InvariantCulture);

    private static object UpdateBody(
        string name, DateTime start, DateTime end, bool publish = true, int categoryId = 1) => new
        {
            name,
            price = 9.90m,
            priceBefore = 19.90m,
            dateStart = start,
            dateEnd = end,
            publish,
            categoryId,
            productType = "default",
        };

    // ===============================
    // EDIT
    // ===============================

    [SkippableFact]
    public async Task Editing_IsRefusedForWhatCannotBeEdited()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var start = DateTime.UtcNow.AddDays(-1);
        var end = DateTime.UtcNow.AddDays(10);

        var missing = await admin.PutAsJsonAsync("/api/v1/item-promotions/987654", UpdateBody("x", start, end));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var promotion = await TestData.CreatePromotionAsync(admin, TestData.Unique("Editavel"));

        var inverted = await admin.PutAsJsonAsync(
            $"/api/v1/item-promotions/{promotion.Id}", UpdateBody("x", end, start));
        Assert.Equal(HttpStatusCode.BadRequest, inverted.StatusCode);

        var noCategory = await admin.PutAsJsonAsync(
            $"/api/v1/item-promotions/{promotion.Id}", UpdateBody("x", start, end, categoryId: 987654));
        Assert.Equal(HttpStatusCode.BadRequest, noCategory.StatusCode);

        (await admin.PatchAsync($"/api/v1/item-promotions/{promotion.Id}/archive", null)).EnsureSuccessStatusCode();

        var archived = await admin.PutAsJsonAsync(
            $"/api/v1/item-promotions/{promotion.Id}", UpdateBody("x", start, end));
        Assert.Equal(HttpStatusCode.BadRequest, archived.StatusCode);
    }

    [SkippableFact]
    public async Task Unpublishing_IsRecordedInTheHistory()
    {
        // "Was it pulled early" is only answerable if the pull is written down.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var promotion = await TestData.CreatePromotionAsync(admin, TestData.Unique("Despublicada"));

        var updated = await admin.PutAsJsonAsync(
            $"/api/v1/item-promotions/{promotion.Id}",
            UpdateBody(promotion.Name, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(10), publish: false));

        updated.EnsureSuccessStatusCode();
        Assert.Equal(PromotionStatus.Draft, (await updated.Content.ReadFromJsonAsync<ItemPromotionResponseDto>())!.Status);

        var history = await admin.GetFromJsonAsync<List<PromotionStatusHistoryDto>>(
            $"/api/v1/item-promotions/{promotion.Id}/history");

        Assert.Contains(history!, h => h.ToStatus == PromotionStatus.Draft && h.Reason == "edited");
    }

    [SkippableFact]
    public async Task TheHistoryOfAPromotionThatDoesNotExist_IsNotFound()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var response = await admin.GetAsync("/api/v1/item-promotions/987654/history");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ===============================
    // ARCHIVE / REACTIVATE
    // ===============================

    [SkippableFact]
    public async Task Archiving_TwiceOrNothing_IsRefused()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await admin.PatchAsync("/api/v1/item-promotions/987654/archive", null)).StatusCode);

        var promotion = await TestData.CreatePromotionAsync(admin, TestData.Unique("Arquivada"));

        (await admin.PatchAsync($"/api/v1/item-promotions/{promotion.Id}/archive", null)).EnsureSuccessStatusCode();

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await admin.PatchAsync($"/api/v1/item-promotions/{promotion.Id}/archive", null)).StatusCode);
    }

    [SkippableFact]
    public async Task Reactivating_NeedsASourceAndAValidWindow()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var window = new { dateStart = DateTime.UtcNow, dateEnd = DateTime.UtcNow.AddDays(5) };

        var missing = await admin.PostAsJsonAsync("/api/v1/item-promotions/987654/reactivate", window);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var promotion = await TestData.CreatePromotionAsync(admin, TestData.Unique("Reativada"));

        var inverted = await admin.PostAsJsonAsync(
            $"/api/v1/item-promotions/{promotion.Id}/duplicate",
            new { dateStart = window.dateEnd, dateEnd = window.dateStart });

        Assert.Equal(HttpStatusCode.BadRequest, inverted.StatusCode);
    }

    [SkippableFact]
    public async Task Reactivating_CanRepriceTheNewRun_AndKeepsTheOldPricesOtherwise()
    {
        // The next run of a campaign is often at a different price; the old run's
        // prices stay on the old row, where the reports compare them.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var source = await TestData.CreatePromotionAsync(admin, TestData.Unique("Reprecificada"));
        var window = new { dateStart = DateTime.UtcNow.AddDays(-1), dateEnd = DateTime.UtcNow.AddDays(5) };

        var repriced = await admin.PostAsJsonAsync(
            $"/api/v1/item-promotions/{source.Id}/duplicate",
            new { window.dateStart, window.dateEnd, price = 7.50m, priceBefore = 15.00m });
        var unchanged = await admin.PostAsJsonAsync(
            $"/api/v1/item-promotions/{source.Id}/duplicate", window);

        var cheaper = (await repriced.Content.ReadFromJsonAsync<ItemPromotionResponseDto>())!;
        var same = (await unchanged.Content.ReadFromJsonAsync<ItemPromotionResponseDto>())!;

        Assert.Equal((7.50m, 15.00m), (cheaper.Price, cheaper.PriceBefore));
        Assert.Equal((source.Price, source.PriceBefore), (same.Price, same.PriceBefore));
        Assert.Equal(PromotionStatus.Active, cheaper.Status);
    }

    [SkippableFact]
    public async Task Reactivating_IntoAWindowThatAlreadyEnded_RecordsItAsExpired()
    {
        // Back-filling a run that happened offline: it must not show up as live.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var source = await TestData.CreatePromotionAsync(admin, TestData.Unique("Retroativa"));

        var response = await admin.PostAsJsonAsync(
            $"/api/v1/item-promotions/{source.Id}/reactivate",
            new { dateStart = DateTime.UtcNow.AddDays(-10), dateEnd = DateTime.UtcNow.AddDays(-3) });

        var clone = (await response.Content.ReadFromJsonAsync<ItemPromotionResponseDto>())!;

        Assert.Equal(PromotionStatus.Expired, clone.Status);
    }

    [SkippableFact]
    public async Task TheAdminList_TakesAnyStatusOrNone_ButNotAnUnknownOne()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var draft = await TestData.CreatePromotionAsync(admin, TestData.Unique("Listada"), publish: false);

        var everything = await admin.GetFromJsonAsync<PagedResultDto<ItemPromotionResponseDto>>(
            "/api/v1/item-promotions?page=1&pageSize=100");
        var drafts = await admin.GetFromJsonAsync<PagedResultDto<ItemPromotionResponseDto>>(
            "/api/v1/item-promotions?status=Draft&page=1&pageSize=100");
        var unknown = await admin.GetAsync("/api/v1/item-promotions?status=Deleted");

        Assert.True(everything!.TotalItems >= drafts!.TotalItems);
        Assert.All(drafts.Items, p => Assert.Equal(PromotionStatus.Draft, p.Status));
        Assert.Contains(drafts.Items, p => p.Id == draft.Id);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [SkippableFact]
    public async Task ADraft_IsCreatedUnpublished()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var draft = await TestData.CreatePromotionAsync(admin, TestData.Unique("Rascunho"), publish: false);

        Assert.Equal(PromotionStatus.Draft, draft.Status);
    }

    [SkippableFact]
    public async Task TheService_RefusesAPromotionWithNoImage()
    {
        // The API's [Required] stops this first; the service must not depend on it.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        using var scope = _fixture.Services.CreateScope();
        var promotions = scope.ServiceProvider.GetRequiredService<IPromotionService>();

        var result = await promotions.CreateAsync(
            new ItemPromotionCreateRequestDto
            {
                Name = "Sem imagem",
                Price = 1m,
                DateStart = DateTime.UtcNow,
                DateEnd = DateTime.UtcNow.AddDays(1),
                CategoryId = 1,
                Image = null!,
            },
            userId: 1,
            userName: "admin");

        Assert.False(result.Succeeded);
    }

    // ===============================
    // LISTINGS
    // ===============================

    [SkippableFact]
    public async Task ThePublicListings_Answer()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var created = await TestData.CreatePromotionAsync(admin, TestData.Unique("Listada"));

        var all = await admin.GetFromJsonAsync<List<ItemPromotionResponseDto>>("/api/v1/item-promotions/all");
        var active = await admin.GetFromJsonAsync<List<ItemPromotionResponseDto>>("/api/v1/item-promotions/active/all");
        var recent = await admin.GetFromJsonAsync<List<ItemPromotionResponseDto>>(
            $"/api/v1/item-promotions/created-after?minCreatedAt={Iso(DateTime.UtcNow.AddHours(-1))}");
        var everything = await admin.GetFromJsonAsync<List<ItemPromotionResponseDto>>(
            "/api/v1/item-promotions/created-after");

        Assert.Contains(all!, p => p.Id == created.Id);
        Assert.Contains(active!, p => p.Id == created.Id);
        Assert.Contains(recent!, p => p.Id == created.Id);
        Assert.Contains(everything!, p => p.Id == created.Id);
    }

    [SkippableTheory]
    [InlineData("priceAsc")]
    [InlineData("priceDesc")]
    [InlineData("newest")]
    [InlineData("name")]
    [InlineData("endingSoon")]
    public async Task TheGrid_SortsAsAsked(string sort)
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var page = await client.GetFromJsonAsync<PagedResultDto<ItemPromotionResponseDto>>(
            $"/api/v1/item-promotions/active?page=1&pageSize=50&filter.categoryId=1&filter.sort={sort}");

        var items = page!.Items;
        Assert.All(items, p => Assert.Equal(1, p.CategoryId));

        switch (sort)
        {
            case "priceAsc":
                Assert.Equal(items.Select(p => p.Price).Order(), items.Select(p => p.Price));
                break;
            case "priceDesc":
                Assert.Equal(items.Select(p => p.Price).OrderDescending(), items.Select(p => p.Price));
                break;
            case "newest":
                Assert.Equal(items.Select(p => p.CreatedAt).OrderDescending(), items.Select(p => p.CreatedAt));
                break;
            case "name":
                // As MySQL's utf8mb4_0900_ai_ci orders them, which is what a shopper
                // expects: "Água" beside "Agua", not after "Zinco". Ordinal only
                // agreed while every name started with a plain letter; one named
                // "-50% Dipirona" was enough to tell the two apart.
                var collation = StringComparer.Create(
                    CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
                Assert.Equal(items.Select(p => p.Name).Order(collation), items.Select(p => p.Name), StringComparer.Ordinal);
                break;
            default:
                Assert.Equal(items.Select(p => p.DateEnd).Order(), items.Select(p => p.DateEnd));
                break;
        }
    }

    [SkippableFact]
    public async Task TheAdminListings_ValidateAndClamp()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var badStatus = await admin.GetAsync("/api/v1/item-promotions?status=Deleted");
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);

        var missing = await admin.GetFromJsonAsync<Dictionary<string, int>>(
            "/api/v1/item-promotions/missing-images/count");
        Assert.True(missing!["count"] >= 0);

        // Out-of-range paging falls back to the defaults rather than failing.
        var media = await admin.GetFromJsonAsync<PagedResultDto<MediaAssetDto>>(
            "/api/v1/item-promotions/media-assets?page=0&pageSize=500");

        Assert.Equal(1, media!.Page);
        Assert.Equal(24, media.PageSize);

        // Both ends of the range: a page of nothing is as wrong as one of 500.
        var empty = await admin.GetFromJsonAsync<PagedResultDto<MediaAssetDto>>(
            "/api/v1/item-promotions/media-assets?pageSize=0");
        var asked = await admin.GetFromJsonAsync<PagedResultDto<MediaAssetDto>>(
            "/api/v1/item-promotions/media-assets?page=2&pageSize=5");

        Assert.Equal(24, empty!.PageSize);
        Assert.Equal((2, 5), (asked!.Page, asked.PageSize));
    }

    // ===============================
    // OPERATIONAL ALERTS
    // ===============================

    [SkippableFact]
    public async Task TheAlerts_NameEveryKindOfProblem()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var expiring = await TestData.CreatePromotionAsync(
            admin, TestData.Unique("Acabando"), dateStart: Iso(DateTime.UtcNow.AddDays(-1)),
            dateEnd: Iso(DateTime.UtcNow.AddDays(3)));
        var stale = await TestData.CreatePromotionAsync(admin, TestData.Unique("Vencida ativa"));
        var (_, shopToday) = await TestData.ShopTodayAsync(_fixture);
        var lastDay = await TestData.CreatePromotionAsync(
            admin, TestData.Unique("Ultimo dia"), dateStart: TestData.Day(shopToday.AddDays(-5)),
            dateEnd: TestData.Day(shopToday));
        var inverted = await TestData.CreatePromotionAsync(admin, TestData.Unique("Preco invertido"));
        var orphan = await TestData.CreatePromotionAsync(
            admin, TestData.Unique("Sem arquivo"), image: TestData.UniquePng());

        // States the API refuses to create, but an edit, an import or the passing
        // of time can still produce - which is what the alerts exist for.
        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Two days back, not one: the end's whole day counts, and "yesterday"
            // in UTC can still be today on the shop's clock.
            await db.ItemPromotions.Where(p => p.Id == stale.Id).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.DateStart, DateTime.UtcNow.AddDays(-10))
                .SetProperty(p => p.DateEnd, DateTime.UtcNow.AddDays(-2))
                .SetProperty(p => p.Status, PromotionStatus.Active));

            await db.ItemPromotions.Where(p => p.Id == inverted.Id).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Price, 50m)
                .SetProperty(p => p.PriceBefore, 40m));

            var assetId = await db.ItemPromotions.Where(p => p.Id == orphan.Id).Select(p => p.MediaAssetId).SingleAsync();
            await db.MediaAssets.Where(a => a.Id == assetId).ExecuteUpdateAsync(s => s.SetProperty(a => a.IsMissing, true));
        }

        var alerts = await admin.GetFromJsonAsync<List<OperationalAlertDto>>("/api/v1/analytics/alerts");

        Assert.Contains(alerts!, a => a.Kind == "expiring" && a.PromotionId == expiring.Id);
        Assert.Contains(alerts!, a => a.Kind == "expired-still-active" && a.PromotionId == stale.Id);
        // Its last day is today: about to end, not already over.
        Assert.Contains(alerts!, a => a.Kind == "expiring" && a.PromotionId == lastDay.Id);
        Assert.DoesNotContain(alerts!, a => a.Kind == "expired-still-active" && a.PromotionId == lastDay.Id);
        Assert.Contains(alerts!, a => a.Kind == "price-not-a-discount" && a.PromotionId == inverted.Id);
        Assert.Contains(alerts!, a => a.Kind == "missing-image");
    }

    [SkippableFact]
    public async Task UploadingTheSameArtworkAgain_ClearsAStaleMissingFlag()
    {
        // The flag said the file was gone, but it is on disk: an upload of the same
        // bytes proves it, and every promotion sharing the asset shows its image again.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var artwork = TestData.UniquePng();
        var first = await TestData.CreatePromotionAsync(admin, TestData.Unique("Arte marcada"), image: artwork);

        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var assetId = await db.ItemPromotions.Where(p => p.Id == first.Id).Select(p => p.MediaAssetId).SingleAsync();
            await db.MediaAssets.Where(a => a.Id == assetId).ExecuteUpdateAsync(s => s.SetProperty(a => a.IsMissing, true));
        }

        var flagged = await admin.GetFromJsonAsync<ItemPromotionResponseDto>($"/api/v1/item-promotions/{first.Id}");
        Assert.True(flagged!.ImageMissing);

        var second = await TestData.CreatePromotionAsync(admin, TestData.Unique("Arte reenviada"), image: artwork);
        var restored = await admin.GetFromJsonAsync<ItemPromotionResponseDto>($"/api/v1/item-promotions/{first.Id}");

        Assert.False(second.ImageMissing);
        Assert.False(restored!.ImageMissing);
    }

    // ===============================
    // THE LAST DAY
    // ===============================

    [SkippableFact]
    public async Task APromotionEndingToday_IsActiveAndOnTheStorefront_AndOneEndedYesterdayIsNot()
    {
        // Seen on 2026-11-27 at 00:21 in Sao Paulo: created with today as its end,
        // a promotion was born Expired and the storefront did not list it. The
        // form stores the end's midnight, and that midnight was read as the end.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);
        using var visitor = _fixture.CreateClient();

        var (zone, today) = await TestData.ShopTodayAsync(_fixture);
        var batch = Guid.NewGuid().ToString("N")[..8];

        var endsToday = await TestData.CreatePromotionAsync(
            admin, $"Ultimo dia {batch}", dateStart: TestData.Day(today.AddDays(-3)), dateEnd: TestData.Day(today));
        var endedYesterday = await TestData.CreatePromotionAsync(
            admin, $"Acabou ontem {batch}", dateStart: TestData.Day(today.AddDays(-3)),
            dateEnd: TestData.Day(today.AddDays(-1)));

        Assert.Equal(PromotionStatus.Active, endsToday.Status);
        Assert.Equal(PromotionStatus.Expired, endedYesterday.Status);

        // A visitor in the shop's own zone, as the storefront asks.
        var listed = await visitor.GetFromJsonAsync<PagedResultDto<ItemPromotionResponseDto>>(
            $"/api/v1/item-promotions/active?page=1&pageSize=50&timeZone={Uri.EscapeDataString(zone)}"
            + $"&filter.search={batch}");
        var all = await visitor.GetFromJsonAsync<List<ItemPromotionResponseDto>>("/api/v1/item-promotions/active/all");

        Assert.Equal([endsToday.Id], listed!.Items.Select(p => p.Id));
        Assert.Contains(all!, p => p.Id == endsToday.Id);
        Assert.DoesNotContain(all!, p => p.Id == endedYesterday.Id);
    }

    // ===============================
    // FLOATING DATES
    // ===============================

    [SkippableFact]
    public async Task EveryWrite_EchoesItsDatesExactlyAsALaterReadReturnsThem()
    {
        // The window is floating wall-clock time. A write bound with a "Z" used to
        // answer "2026-12-01T00:00:00Z" while every later read said
        // "2026-12-01T00:00:00" - and a browser in Brazil prints the first as
        // 30 November, so the admin list showed the day before after each save.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        static (string Start, string End) DatesOf(System.Text.Json.JsonElement promotion) =>
            (promotion.GetProperty("dateStart").GetString()!, promotion.GetProperty("dateEnd").GetString()!);

        // The dates exactly as written, compared with a fresh read; returns the id.
        async Task<int> AssertMatchesARead(HttpResponseMessage written, string expectedStart)
        {
            written.EnsureSuccessStatusCode();
            using var echoed = System.Text.Json.JsonDocument.Parse(await written.Content.ReadAsStringAsync());
            var id = echoed.RootElement.GetProperty("id").GetInt32();

            using var reading = System.Text.Json.JsonDocument.Parse(
                await admin.GetStringAsync($"/api/v1/item-promotions/{id}"));

            Assert.Equal(DatesOf(reading.RootElement), DatesOf(echoed.RootElement));
            Assert.Equal(expectedStart, DatesOf(echoed.RootElement).Start);

            return id;
        }

        // Create: multipart, as the admin form sends it.
        var png = new ByteArrayContent(TestData.UniquePng());
        png.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        using var form = new MultipartFormDataContent
        {
            { new StringContent(TestData.Unique("Datas flutuantes")), "Name" },
            { new StringContent("9.90"), "Price" },
            { new StringContent("2026-12-01T00:00:00Z"), "DateStart" },
            { new StringContent("2026-12-31T00:00:00Z"), "DateEnd" },
            { new StringContent("1"), "CategoryId" },
            { new StringContent("default"), "ProductType" },
            { png, "Image", "promo.png" },
        };
        var id = await AssertMatchesARead(
            await admin.PostAsync("/api/v1/item-promotions", form), "2026-12-01T00:00:00");

        // Update: JSON, with the "Z" the admin form used to put on every date.
        var updated = await admin.PutAsync($"/api/v1/item-promotions/{id}", new StringContent(
            """
            {"name":"Datas flutuantes","price":9.9,"dateStart":"2026-12-02T00:00:00.000Z",
             "dateEnd":"2026-12-30T00:00:00.000Z","publish":true,"categoryId":1,"productType":"default"}
            """,
            Encoding.UTF8,
            "application/json"));
        await AssertMatchesARead(updated, "2026-12-02T00:00:00");

        // Reactivate and duplicate share the route's implementation.
        var duplicated = await admin.PostAsync($"/api/v1/item-promotions/{id}/duplicate", new StringContent(
            """{"dateStart":"2027-01-05T00:00:00Z","dateEnd":"2027-01-20T00:00:00Z"}""",
            Encoding.UTF8,
            "application/json"));
        await AssertMatchesARead(duplicated, "2027-01-05T00:00:00");
    }

    // ===============================
    // REPLACE IMAGE
    // ===============================

    private static MultipartFormDataContent ImageForm(byte[] bytes)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");

        return new MultipartFormDataContent { { file, "Image", "nova.png" } };
    }

    [SkippableFact]
    public async Task ReplacingTheImage_MovesOnlyThatPromotion_AndKeepsItsFields()
    {
        // A duplicate shares the original's asset. Changing the artwork of one
        // must not rewrite what the other displayed.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var original = await TestData.CreatePromotionAsync(admin, TestData.Unique("Arte antiga"), image: TestData.UniquePng());
        var duplicated = await admin.PostAsJsonAsync(
            $"/api/v1/item-promotions/{original.Id}/duplicate",
            new { dateStart = DateTime.UtcNow, dateEnd = DateTime.UtcNow.AddDays(7) });
        var copy = (await duplicated.Content.ReadFromJsonAsync<ItemPromotionResponseDto>())!;
        Assert.Equal(original.ImageUrl, copy.ImageUrl);

        var response = await admin.PutAsync($"/api/v1/item-promotions/{original.Id}/image", ImageForm(TestData.UniquePng()));
        var replaced = (await response.Content.ReadFromJsonAsync<ItemPromotionResponseDto>())!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(original.ImageUrl, replaced.ImageUrl);
        Assert.Equal((original.Name, original.Price, original.Status), (replaced.Name, replaced.Price, replaced.Status));

        // Past the read cache: what the storefront and the admin are now served.
        var served = await admin.GetFromJsonAsync<ItemPromotionResponseDto>($"/api/v1/item-promotions/{original.Id}");
        var untouched = await admin.GetFromJsonAsync<ItemPromotionResponseDto>($"/api/v1/item-promotions/{copy.Id}");
        Assert.Equal(replaced.ImageUrl, served!.ImageUrl);
        Assert.Equal(original.ImageUrl, untouched!.ImageUrl);

        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IPromotionImageStorage>();

        var row = await db.ItemPromotions.Include(p => p.MediaAsset).SingleAsync(p => p.Id == original.Id);
        Assert.Equal(row.MediaAsset!.FilePath, row.ImagePath);
        Assert.True(await storage.ExistsAsync(row.ImagePath));

        var audit = await db.AuditLog
            .Where(e => e.Action == "replace-image" && e.EntityId == original.Id)
            .SingleAsync();
        Assert.Equal(ApiFixture.AdminUsername, audit.UserName);
        Assert.Contains($"\"to\":{row.MediaAssetId}", audit.Changes);
    }

    [SkippableFact]
    public async Task ReplacingTheImage_RefusesAnArchivedPromotion_ANonImage_AndAnUnknownId()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var archived = await TestData.CreatePromotionAsync(admin, TestData.Unique("Arquivada, arte fixa"));
        (await admin.PatchAsync($"/api/v1/item-promotions/{archived.Id}/archive", null)).EnsureSuccessStatusCode();
        var live = await TestData.CreatePromotionAsync(admin, TestData.Unique("Arte recusada"));

        var onArchived = await admin.PutAsync($"/api/v1/item-promotions/{archived.Id}/image", ImageForm(TestData.UniquePng()));
        var notAnImage = await admin.PutAsync(
            $"/api/v1/item-promotions/{live.Id}/image",
            ImageForm(Encoding.ASCII.GetBytes("MZ this is an executable, not a picture")));
        var unknown = await admin.PutAsync("/api/v1/item-promotions/987654/image", ImageForm(TestData.UniquePng()));

        Assert.Equal(HttpStatusCode.BadRequest, onArchived.StatusCode);
        Assert.Contains("arquivada", await onArchived.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, notAnImage.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        // The refused upload left the promotion as it was.
        var kept = await admin.GetFromJsonAsync<ItemPromotionResponseDto>($"/api/v1/item-promotions/{live.Id}");
        Assert.Equal(live.ImageUrl, kept!.ImageUrl);
    }

    [SkippableFact]
    public async Task ReplacingTheImage_OfARowFromBeforeTheMediaLibrary_RecordsThatThereWasNoAsset()
    {
        // A promotion saved before media assets existed points at its file by path
        // alone until the backfill reaches it. Giving it new artwork has to work all
        // the same, and the history has to say "from nothing", not invent an id.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var legacy = await TestData.CreatePromotionAsync(admin, TestData.Unique("Arte de antes"), image: TestData.UniquePng());
        using (var seed = _fixture.Services.CreateScope())
        {
            await seed.ServiceProvider.GetRequiredService<AppDbContext>().ItemPromotions
                .Where(p => p.Id == legacy.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.MediaAssetId, (int?)null));
        }

        var response = await admin.PutAsync($"/api/v1/item-promotions/{legacy.Id}/image", ImageForm(TestData.UniquePng()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.ItemPromotions.SingleAsync(p => p.Id == legacy.Id);
        var audit = await db.AuditLog
            .Where(e => e.Action == "replace-image" && e.EntityId == legacy.Id)
            .SingleAsync();

        Assert.NotNull(row.MediaAssetId);
        Assert.Contains($"\"from\":null,\"to\":{row.MediaAssetId}", audit.Changes);
    }

    [SkippableFact]
    public async Task ReplacingTheImage_IsForAdminsOnly()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var anonymous = _fixture.CreateClient();

        var response = await anonymous.PutAsync("/api/v1/item-promotions/1/image", ImageForm(TestData.UniquePng()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task UploadingTheSameArtworkAgain_RestoresAFileLostFromStorage()
    {
        // An object deleted from the bucket by hand leaves its row behind. Uploading
        // the artwork again is the admin's way back, and it used to reuse the row
        // and hand the new promotion the same dead path as the old ones.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var artwork = TestData.UniquePng();
        var first = await TestData.CreatePromotionAsync(admin, TestData.Unique("Arte perdida"), image: artwork);
        var duplicated = await admin.PostAsJsonAsync(
            $"/api/v1/item-promotions/{first.Id}/duplicate",
            new { dateStart = DateTime.UtcNow, dateEnd = DateTime.UtcNow.AddDays(7) });
        var rerun = (await duplicated.Content.ReadFromJsonAsync<ItemPromotionResponseDto>())!;

        string lostPath;
        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var storage = scope.ServiceProvider.GetRequiredService<IPromotionImageStorage>();

            lostPath = await db.ItemPromotions.Where(p => p.Id == first.Id).Select(p => p.ImagePath).SingleAsync();
            await storage.DeleteAsync(lostPath);
            Assert.False(await storage.ExistsAsync(lostPath));
        }

        var reuploaded = await TestData.CreatePromotionAsync(admin, TestData.Unique("Arte de volta"), image: artwork);

        string restoredPath;
        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var storage = scope.ServiceProvider.GetRequiredService<IPromotionImageStorage>();

            var rows = await db.ItemPromotions
                .Where(p => p.Id == first.Id || p.Id == rerun.Id || p.Id == reuploaded.Id)
                .Include(p => p.MediaAsset)
                .ToListAsync();

            // Still one asset, now on a file that exists - and every promotion
            // sharing it moved with it, not only the one just created.
            var asset = Assert.Single(rows.Select(p => p.MediaAsset!).DistinctBy(a => a.Id));
            restoredPath = asset.FilePath;

            Assert.NotEqual(lostPath, restoredPath);
            Assert.True(await storage.ExistsAsync(restoredPath));
            Assert.False(asset.IsMissing);
            Assert.All(rows, p => Assert.Equal(restoredPath, p.ImagePath));
        }

        // What the storefront is served, past the read cache.
        var served = await admin.GetFromJsonAsync<ItemPromotionResponseDto>($"/api/v1/item-promotions/{first.Id}");
        Assert.EndsWith(restoredPath, served!.ImageUrl);
    }

    // ===============================
    // REFUSALS ELSEWHERE
    // ===============================

    [SkippableFact]
    public async Task ABatchOfUnknownEvents_IsAcceptedAsNothing()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/analytics/events", new
        {
            events = new[] { new { eventType = "page_scroll", sessionKey = Guid.NewGuid().ToString("N") } },
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(0, (await response.Content.ReadFromJsonAsync<Dictionary<string, int>>())!["accepted"]);
    }

    [SkippableFact]
    public async Task BrokenJsonSentAsPlainText_IsABadRequest()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        using var body = new StringContent("{\"events\":[", Encoding.UTF8, "text/plain");
        var response = await client.PostAsync("/api/v1/analytics/events", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SkippableFact]
    public async Task AnOrder_IsRefusedForAnUnknownFulfilmentOrPromotion()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var client = _fixture.CreateClient();

        var badType = await client.PostAsJsonAsync("/api/v1/orders", new
        {
            fulfillmentType = "drone",
            items = new[] { new { name = "x", unitPrice = 1m, quantity = 1 } },
        });

        var ghost = await client.PostAsJsonAsync("/api/v1/orders", new
        {
            fulfillmentType = "pickup",
            items = new[] { new { promotionId = 987654, name = "x", unitPrice = 1m, quantity = 1 } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, badType.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, ghost.StatusCode);

        // An empty basket: the DTO's [MinLength] stops it first, the service too.
        using var scope = _fixture.Services.CreateScope();
        var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();

        var empty = await orders.CreateAsync(new CreateOrderDto { FulfillmentType = "pickup", Items = [] });
        Assert.False(empty.Succeeded);
    }

    [SkippableFact]
    public async Task Categories_RefuseADuplicateNameAndAMissingId()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var listed = await admin.GetFromJsonAsync<List<CategoryDto>>("/api/v1/categories");
        Assert.NotEmpty(listed!);

        // Category names are capped at 30 characters.
        var created = await admin.PostAsJsonAsync("/api/v1/categories", new { name = $"Cat {Guid.NewGuid():N}"[..20] });
        created.EnsureSuccessStatusCode();
        var category = (await created.Content.ReadFromJsonAsync<CategoryDto>())!;

        var clash = await admin.PutAsJsonAsync($"/api/v1/categories/{category.Id}", new { name = listed![0].Name });
        Assert.Equal(HttpStatusCode.BadRequest, clash.StatusCode);

        var gone = await admin.DeleteAsync("/api/v1/categories/987654");
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }
}

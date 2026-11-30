using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Storefront.Api.DTOs.ItemPromotion;
using Storefront.Api.Models;
using Storefront.Api.Services;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// CSV export: what a shop owner opens in Excel.
/// </summary>
[Collection(ApiCollection.Name)]
public class ExportEndpointsTests
{
    private static readonly string[] Datasets =
        ["promotions", "promotion-performance", "funnel-daily", "orders", "order-items", "audit-log"];

    private readonly ApiFixture _fixture;

    public ExportEndpointsTests(ApiFixture fixture) => _fixture = fixture;

    [SkippableFact]
    public async Task TheDatasetList_NamesEveryExport()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var listed = await admin.GetFromJsonAsync<List<string>>("/api/v1/exports");

        Assert.Equal(Datasets, listed);
    }

    [SkippableFact]
    public async Task Exports_AreForAdminsOnly()
    {
        // Order totals and the audit trail are business data, even without a
        // single personal field in them.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var anonymous = _fixture.CreateClient();

        var response = await anonymous.GetAsync("/api/v1/exports/orders");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task AnUnknownDataset_IsRefused()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var response = await admin.GetAsync("/api/v1/exports/passwords");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SkippableTheory]
    [InlineData("promotions", "id,name,price,price_before,status")]
    [InlineData("promotion-performance", "promotion_id,name,status,source_promotion_id,views")]
    [InlineData("funnel-daily", "stat_date,event_type,promotion_id,event_count,unique_sessions")]
    [InlineData("orders", "order_number,created_at,fulfillment_type,payment_method,delivery_city")]
    [InlineData("order-items", "order_number,created_at,promotion_id,name,unit_price")]
    [InlineData("audit-log", "occurred_at,user_id,user_name,action,entity_type")]
    public async Task EachDataset_DownloadsAsExcelReadyCsv(string dataset, string headerStart)
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var response = await admin.GetAsync($"/api/v1/exports/{dataset}");
        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith($"attachment; filename=\"{dataset}_", response.Content.Headers.ContentDisposition!.ToString());

        // UTF-8 with a byte order mark, or Excel in pt-BR mangles every accent.
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        Assert.StartsWith(headerStart, Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
    }

    [SkippableFact]
    public async Task AReversedRange_IsReadTheRightWayRound()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var response = await admin.GetAsync("/api/v1/exports/orders?from=2026-12-31&to=2026-01-01");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("orders_20260101_20261231.csv", response.Content.Headers.ContentDisposition!.ToString());
    }

    [SkippableFact]
    public async Task TheText_CannotRunAsASpreadsheetFormula()
    {
        // A name starting with "=" becomes a formula in Excel - a correctness
        // problem, and a way to plant a malicious HYPERLINK in the owner's sheet.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        await TestData.CreatePromotionAsync(admin, "=HYPERLINK(\"x\"),y");

        var csv = await DownloadAsync(admin, "promotions");

        Assert.Contains("\"'=HYPERLINK(\"\"x\"\"),y\"", csv);
    }

    [SkippableTheory]
    [InlineData("-50% Dipirona")]
    [InlineData("+Saúde Vitamina C")]
    [InlineData("@farmacia Protetor")]
    public async Task EveryFormulaPrefix_IsDefused(string name)
    {
        // "-50%" is how a shop names a sale, and Excel reads it as a subtraction.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var unique = $"{name} {Guid.NewGuid():N}"[..(name.Length + 9)];
        await TestData.CreatePromotionAsync(admin, unique);

        var csv = await DownloadAsync(admin, "promotions");

        Assert.Contains($",'{unique},", csv);
    }

    [SkippableFact]
    public async Task AnArchivedRunAndItsSuccessor_ExportTheirLineage()
    {
        // The archive date and the source id are what let a spreadsheet tell two
        // runs of one campaign apart; both are blank for a promotion that has neither.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var first = await TestData.CreatePromotionAsync(admin, TestData.Unique("Primeira rodada"));
        (await admin.PatchAsync($"/api/v1/item-promotions/{first.Id}/archive", null)).EnsureSuccessStatusCode();

        var again = await admin.PostAsJsonAsync(
            $"/api/v1/item-promotions/{first.Id}/reactivate",
            new { dateStart = DateTime.UtcNow, dateEnd = DateTime.UtcNow.AddDays(7) });
        var second = (await again.Content.ReadFromJsonAsync<ItemPromotionResponseDto>())!;

        var rows = (await DownloadAsync(admin, "promotions")).Split('\n');
        var firstRow = rows.Single(r => r.StartsWith($"{first.Id},", StringComparison.Ordinal)).Split(',');
        var secondRow = rows.Single(r => r.StartsWith($"{second.Id},", StringComparison.Ordinal)).Split(',');

        // id,name,price,price_before,status,date_start,date_end,source_promotion_id,
        // created_by,created_at,archived_at,image_missing
        Assert.Equal(PromotionStatus.Archived, firstRow[4]);
        Assert.Equal(string.Empty, firstRow[7]);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}$", firstRow[10]);

        Assert.Equal(first.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), secondRow[7]);
        Assert.Equal(string.Empty, secondRow[10]);
    }

    [SkippableFact]
    public async Task OrdersAndTheirItems_AreExportedWithoutAnyCustomerData()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var promotion = await TestData.CreatePromotionAsync(admin, TestData.Unique("Exportado"));
        var order = await TestData.PlaceOrderAsync(admin, promotion.Id, promotion.Name, deliveryCity: "Bauru");

        var orders = await DownloadAsync(admin, "orders");
        var items = await DownloadAsync(admin, "order-items");

        var orderLine = orders.Split('\n').Single(l => l.StartsWith(order.OrderNumber, StringComparison.Ordinal));
        Assert.Contains(",delivery,pix,Bauru,19.80,8.00,27.80,", orderLine);

        // The name as ordered, not the promotion's current one.
        Assert.Contains($"{order.OrderNumber},", items);
        Assert.Contains($",{promotion.Id},{promotion.Name},9.90,2,19.80", items);
    }

    [SkippableFact]
    public async Task TheAuditLog_RecordsWhatTheAdminDid()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var promotion = await TestData.CreatePromotionAsync(admin, TestData.Unique("Auditado"));

        var csv = await DownloadAsync(admin, "audit-log");

        Assert.Contains($",create,ItemPromotion,{promotion.Id},", csv);
    }

    [SkippableFact]
    public async Task TheService_RefusesADatasetItDoesNotKnow()
    {
        // The controller checks first; the service still must not write an
        // empty file and call it a success.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        using var scope = _fixture.Services.CreateScope();
        var exports = scope.ServiceProvider.GetRequiredService<IExportService>();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            exports.WriteCsvAsync("nope", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), Stream.Null));
    }

    private static async Task<string> DownloadAsync(HttpClient admin, string dataset)
    {
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var bytes = await admin.GetByteArrayAsync($"/api/v1/exports/{dataset}?from=2026-01-01&to={today}");

        return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Replace("\r", "", StringComparison.Ordinal);
    }
}

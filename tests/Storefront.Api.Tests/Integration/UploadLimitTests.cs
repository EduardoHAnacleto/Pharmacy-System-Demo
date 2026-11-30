using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Storefront.Api.Data;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// Uploads:MaxFileSizeBytes, which nothing used to read: the only limit was
/// Kestrel's 30 MB, so a photo straight off a phone was accepted whole.
/// </summary>
[Collection(ApiCollection.Name)]
public class UploadLimitTests
{
    private const int Megabyte = 1024 * 1024;

    private readonly ApiFixture _fixture;

    public UploadLimitTests(ApiFixture fixture) => _fixture = fixture;

    /// <summary>A valid PNG header and unique bytes, padded to exactly <paramref name="size"/>.</summary>
    private static byte[] PngOfSize(int size)
    {
        var bytes = new byte[size];
        TestData.UniquePng().CopyTo(bytes, 0);
        return bytes;
    }

    private static MultipartFormDataContent CreateForm(string name, byte[] image)
    {
        var file = new ByteArrayContent(image);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");

        return new MultipartFormDataContent
        {
            { new StringContent(name), "Name" },
            { new StringContent("9.90"), "Price" },
            { new StringContent("2026-01-01T00:00:00"), "DateStart" },
            { new StringContent("2099-12-31T00:00:00"), "DateEnd" },
            { new StringContent("1"), "CategoryId" },
            { new StringContent("default"), "ProductType" },
            { file, "Image", "foto.png" },
        };
    }

    private async Task<bool> ExistsAsync(string name)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ItemPromotions.AnyAsync(p => p.Name == name);
    }

    [SkippableFact]
    public async Task AnImageOfExactlyTheLimit_IsAccepted_AndOneByteMoreIsRefusedWithTheReason()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var atLimit = await admin.PostAsync(
            "/api/v1/item-promotions", CreateForm(TestData.Unique("No limite"), PngOfSize(5 * Megabyte)));

        var tooBigName = TestData.Unique("Um byte a mais");
        var overLimit = await admin.PostAsync(
            "/api/v1/item-promotions", CreateForm(tooBigName, PngOfSize(5 * Megabyte + 1)));

        Assert.Equal(HttpStatusCode.Created, atLimit.StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, overLimit.StatusCode);
        // Rounded up: one byte over 5 MB is not reported as "5 MB".
        Assert.Equal("A imagem tem 5,1 MB; o limite é 5 MB.", await overLimit.Content.ReadAsStringAsync());
        Assert.False(await ExistsAsync(tooBigName));
    }

    [SkippableFact]
    public async Task ABodyDeclaredFarLarger_IsRefusedUnread()
    {
        // A 12 MB photo straight off a phone: its Content-Length alone settles it.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var name = TestData.Unique("Foto do celular");
        var response = await admin.PostAsync("/api/v1/item-promotions", CreateForm(name, PngOfSize(12 * Megabyte)));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("O envio passa do limite de 5 MB por imagem.", await response.Content.ReadAsStringAsync());
        Assert.False(await ExistsAsync(name));
    }

    [SkippableFact]
    public async Task ReplacingAnImage_IsHeldToTheSameLimit()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var promotion = await TestData.CreatePromotionAsync(admin, TestData.Unique("Arte mantida"));

        var file = new ByteArrayContent(PngOfSize(5 * Megabyte + 300 * 1024));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var response = await admin.PutAsync(
            $"/api/v1/item-promotions/{promotion.Id}/image",
            new MultipartFormDataContent { { file, "Image", "nova.png" } });

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("O envio passa do limite de 5 MB por imagem.", await response.Content.ReadAsStringAsync());

        var kept = await admin.GetStringAsync($"/api/v1/item-promotions/{promotion.Id}");
        Assert.Contains(promotion.ImageUrl, kept, StringComparison.Ordinal);
    }

    [SkippableFact]
    public async Task AnUploadToTheLibrary_IsHeldToTheSameLimit()
    {
        // The hero picture goes in through here, and a phone's photo is the
        // likeliest thing to be chosen for it.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var file = new ByteArrayContent(PngOfSize(5 * Megabyte + 300 * 1024));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var response = await admin.PostAsync(
            "/api/v1/item-promotions/media-assets",
            new MultipartFormDataContent { { file, "Image", "topo.png" } });

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("O envio passa do limite de 5 MB por imagem.", await response.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task AnAnonymousUpload_IsTurnedAwayBeforeItsSizeIsEvenLookedAt()
    {
        // Authorization runs first: a stranger cannot make the API read a body.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var anonymous = _fixture.CreateClient();

        var response = await anonymous.PostAsync(
            "/api/v1/item-promotions", CreateForm("x", PngOfSize(12 * Megabyte)));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task TheLimit_IsTheConfiguredOne()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        await using var host = _fixture.WithWebHostBuilder(b => b.UseSetting("Uploads:MaxFileSizeBytes", "1048576"));
        using var admin = host.CreateClient();
        admin.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await LoginHelper.GetAccessTokenAsync(admin));

        var small = await admin.PostAsync(
            "/api/v1/item-promotions", CreateForm(TestData.Unique("Ate 1 MB"), PngOfSize(Megabyte / 2)));
        var large = await admin.PostAsync(
            "/api/v1/item-promotions", CreateForm(TestData.Unique("Passa de 1 MB"), PngOfSize(Megabyte + 10 * 1024)));

        Assert.Equal(HttpStatusCode.Created, small.StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
        Assert.Equal("A imagem tem 1,1 MB; o limite é 1 MB.", await large.Content.ReadAsStringAsync());
    }
}

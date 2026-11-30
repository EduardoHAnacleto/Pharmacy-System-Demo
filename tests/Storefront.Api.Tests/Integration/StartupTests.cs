using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Storefront.Api.DTOs;
using Storefront.Api.DTOs.ItemPromotion;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// What the API refuses to start with, and what it does differently by mode.
/// </summary>
/// <remarks>
/// Each refusal is a misconfiguration that would otherwise start cleanly and fail
/// later and less clearly: on the first upload, the first login, or by serving
/// image URLs that point nowhere.
/// </remarks>
[Collection(ApiCollection.Name)]
public class StartupTests
{
    private readonly ApiFixture _fixture;

    public StartupTests(ApiFixture fixture) => _fixture = fixture;

    [SkippableTheory]
    [InlineData("ConnectionStrings:DefaultConnection", "", "ConnectionStrings:DefaultConnection")]
    [InlineData("Jwt:SigningKey", "too-short", "Jwt:SigningKey")]
    [InlineData("Storage:Provider", "Ftp", "Storage:Provider must be")]
    [InlineData("Storage:Provider", "S3", "Storage:S3:ServiceUrl")]
    // Zero would refuse every image, and cap every request body at 64 KB.
    [InlineData("Uploads:MaxFileSizeBytes", "0", "Uploads:MaxFileSizeBytes")]
    public async Task AMisconfiguredApi_RefusesToStart(string key, string value, string named)
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        await using var host = _fixture.WithWebHostBuilder(b => b.UseSetting(key, value));

        var error = Record.Exception(() => host.CreateClient());

        Assert.NotNull(error);
        Assert.Contains(named, Flatten(error), StringComparison.Ordinal);
    }

    [SkippableFact]
    public async Task OnR2_ImageUrlsPointAtTheBucketsDomain()
    {
        // Production: the storefront is on Pages, the API on EC2, and neither
        // serves an image - the bucket's custom domain does.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        await using var host = _fixture.WithWebHostBuilder(b =>
        {
            b.UseSetting("Storage:Provider", "S3");
            b.UseSetting("Storage:PublicBaseUrl", "https://img.example.com");
            b.UseSetting("Storage:S3:ServiceUrl", "http://127.0.0.1:1");
            b.UseSetting("Storage:S3:Bucket", "images");
            b.UseSetting("Storage:S3:AccessKeyId", "key");
            b.UseSetting("Storage:S3:SecretAccessKey", "secret");
        });

        using var admin = await TestData.AdminClientAsync(_fixture);
        await TestData.CreatePromotionAsync(admin, TestData.Unique("Na borda"));

        using var client = host.CreateClient();
        var page = await client.GetFromJsonAsync<PagedResultDto<ItemPromotionResponseDto>>(
            "/api/v1/item-promotions/active?page=1&pageSize=5");

        Assert.NotEmpty(page!.Items);
        Assert.All(page.Items, p => Assert.StartsWith("https://img.example.com/images/promotions/", p.ImageUrl, StringComparison.Ordinal));
    }

    [SkippableFact]
    public async Task Development_PublishesTheOpenApiDocument_AndProductionDoesNot()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        await using var development = _fixture.WithWebHostBuilder(b => b.UseEnvironment("Development"));
        using var devClient = development.CreateClient();
        using var prodClient = _fixture.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await devClient.GetAsync("/swagger/v1/swagger.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await prodClient.GetAsync("/swagger/v1/swagger.json")).StatusCode);
    }

    private static string Flatten(Exception error)
    {
        var messages = new List<string>();

        for (var current = error; current != null; current = current.InnerException)
            messages.Add(current.Message);

        if (error is AggregateException aggregate)
            messages.AddRange(aggregate.InnerExceptions.Select(e => e.Message));

        return string.Join(" | ", messages);
    }
}

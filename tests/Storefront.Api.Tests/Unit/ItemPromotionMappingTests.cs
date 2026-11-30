using Storefront.Api.Mapping;
using Storefront.Api.Models;
using Storefront.Api.Services;
using Xunit;

namespace Storefront.Api.Tests.Unit;

public class ItemPromotionMappingTests
{
    private const string NoBase = "";
    private const string R2Domain = "https://img.example.com";

    private static ItemPromotion Sample() => new()
    {
        Id = 7,
        Name = "Dipirona 500mg",
        Price = 9.90m,
        PriceBefore = 14.50m,
        ImagePath = "/images/promotions/abc.webp",
        DateStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        DateEnd = new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc),
        Status = PromotionStatus.Active,
        CategoryId = 3,
        ProductType = "default",
        CreatedByUserId = 1,
        CreatedByUserName = "admin",
        CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    [Fact]
    public void ToDto_CopiesEveryField()
    {
        var promotion = Sample();

        var dto = promotion.ToDto(NoBase);

        Assert.Equal(promotion.Id, dto.Id);
        Assert.Equal(promotion.Name, dto.Name);
        Assert.Equal(promotion.Price, dto.Price);
        Assert.Equal(promotion.PriceBefore, dto.PriceBefore);
        Assert.Equal(promotion.DateStart, dto.DateStart);
        Assert.Equal(promotion.DateEnd, dto.DateEnd);
        Assert.Equal(promotion.Status, dto.Status);
        Assert.Equal(promotion.CategoryId, dto.CategoryId);
        Assert.Equal(promotion.ProductType, dto.ProductType);
        Assert.Equal(promotion.CreatedByUserId, dto.CreatedByUserId);
        Assert.Equal(promotion.CreatedByUserName, dto.CreatedByUserName);
    }

    [Fact]
    public void ToDto_LeavesTheImagePathRelative_WhenTheStorageHasNoPublicDomain()
    {
        // Local storage: nginx serves /images from the same origin as the page.
        // The old PublicBaseUrl prefixed the API's own host here and made URLs
        // unusable off the Docker host.
        var dto = Sample().ToDto(NoBase);

        Assert.Equal("/images/promotions/abc.webp", dto.ImageUrl);
    }

    [Fact]
    public void ToDto_PointsAtTheBucketDomain_WhenThereIsOne()
    {
        // R2: the storefront is on Pages and the API on EC2; neither serves the
        // image. The bucket's custom domain does, through Cloudflare's cache.
        var dto = Sample().ToDto(R2Domain);

        Assert.Equal("https://img.example.com/images/promotions/abc.webp", dto.ImageUrl);
    }

    [Fact]
    public void TheCompiledAndQueryProjectionsAgree()
    {
        // The in-memory path and the EF path are the same expression, one compiled.
        // This is the property that stopped POST and GET from disagreeing.
        var promotion = Sample();

        var fromExpression = ItemPromotionMapping.ToResponseDto(R2Domain).Compile()(promotion);
        var fromExtension = promotion.ToDto(R2Domain);

        Assert.Equal(fromExpression.Id, fromExtension.Id);
        Assert.Equal(fromExpression.ImageUrl, fromExtension.ImageUrl);
        Assert.Equal(fromExpression.Name, fromExtension.Name);
        Assert.Equal(fromExpression.Price, fromExtension.Price);
    }

    [Theory]
    [InlineData("https://img.example.com", "/images/promotions/a.png", "https://img.example.com/images/promotions/a.png")]
    [InlineData("https://img.example.com/", "/images/promotions/a.png", "https://img.example.com/images/promotions/a.png")]
    [InlineData("", "/images/promotions/a.png", "/images/promotions/a.png")]
    // A legacy row that already holds a full URL is not given a second origin.
    [InlineData("https://img.example.com", "http://old-host/images/promotions/a.png", "http://old-host/images/promotions/a.png")]
    [InlineData("https://img.example.com", "", "")]
    public void PublicImageUrl_JoinsOnlyWhatNeedsJoining(string baseUrl, string stored, string expected)
    {
        Assert.Equal(expected, PublicImageUrl.Build(baseUrl, stored));
    }

    [Theory]
    // An upload gets the bucket's domain...
    [InlineData("https://img.example.com", "/images/promotions/a.png", "https://img.example.com/images/promotions/a.png")]
    [InlineData("", "/images/promotions/a.png", "/images/promotions/a.png")]
    // ...a file of the site itself does not: there is no such object in the bucket.
    [InlineData("https://img.example.com", "/topo.jpg", "/topo.jpg")]
    [InlineData("https://img.example.com", "/images/promotions/../topo.jpg", "/images/promotions/../topo.jpg")]
    [InlineData("https://img.example.com", "https://cdn.example/shop.webp", "https://cdn.example/shop.webp")]
    [InlineData("https://img.example.com", null, null)]
    public void PublicImageUrl_BuildsOnlyWhatWasUploaded(string baseUrl, string? value, string? expected)
    {
        Assert.Equal(expected, PublicImageUrl.BuildIfUploaded(baseUrl, value));
    }

    [Theory]
    [InlineData("https://img.example.com", "https://img.example.com/images/promotions/a.png", "/images/promotions/a.png")]
    [InlineData("https://img.example.com/", "https://img.example.com/images/promotions/a.png", "/images/promotions/a.png")]
    // A host name has no case; how the admin typed it does not matter.
    [InlineData("https://img.example.com", "https://IMG.example.com/images/promotions/a.png", "/images/promotions/a.png")]
    // On the bucket's domain but outside the uploads area: not a path of ours.
    [InlineData("https://img.example.com", "https://img.example.com/banner.png", "https://img.example.com/banner.png")]
    // Not a prefix of the host: img.example.com.evil is another site.
    [InlineData("https://img.example.com", "https://img.example.com.evil/images/promotions/a.png", "https://img.example.com.evil/images/promotions/a.png")]
    [InlineData("https://img.example.com", "https://cdn.example/shop.webp", "https://cdn.example/shop.webp")]
    [InlineData("https://img.example.com", "/topo.jpg", "/topo.jpg")]
    // Local storage: the URL already is the stored path.
    [InlineData("", "/images/promotions/a.png", "/images/promotions/a.png")]
    [InlineData("https://img.example.com", null, null)]
    public void PublicImageUrl_StoredPathOf_UndoesBuild_ForOurUploadsOnly(
        string baseUrl, string? url, string? expected)
    {
        Assert.Equal(expected, PublicImageUrl.StoredPathOf(baseUrl, url));
    }

    [Theory]
    [InlineData("/images/promotions/abc.webp", "abc.webp")]
    [InlineData("/images/promotions/../../appsettings.json", null)]
    [InlineData("/images/promotions/sub/abc.webp", null)]
    [InlineData("/images/promotions/..\\secrets", null)]
    [InlineData("/other/abc.webp", null)]
    [InlineData("images/promotions/abc.webp", null)]
    [InlineData("", null)]
    public void PromotionImagePaths_OnlyAcceptsFilesInsideTheUploadsArea(string stored, string? expected)
    {
        // The same check guards the disk and the bucket. ImagePath comes from the
        // database, which is not a reason to trust it as a path or an object key.
        Assert.Equal(expected, PromotionImagePaths.FileNameOf(stored));
    }
}

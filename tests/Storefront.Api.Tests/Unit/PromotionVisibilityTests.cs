using Storefront.Api.Models;
using Xunit;

namespace Storefront.Api.Tests.Unit;

/// <summary>
/// The window rule, run in memory: the same expression the storefront query
/// hands the database, compiled, plus the status a write or the sweep derives.
/// </summary>
public class PromotionVisibilityTests
{
    /// <summary>Wall-clock time where the window is read: noon on 15 June.</summary>
    private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0);

    private static readonly DateTime Today = Now.Date;

    private static ItemPromotion WithStatus(string status) => new()
    {
        Name = "Promo",
        ImagePath = "/images/promotions/a.png",
        ProductType = "default",
        CreatedByUserName = "admin",
        Status = status,
        DateStart = Now.AddDays(-1),
        DateEnd = Now.AddDays(1),
    };

    private static bool VisibleAt(ItemPromotion promotion, DateTime now) =>
        PromotionWindow.VisibleAt(now).Compile()(promotion);

    [Theory]
    [InlineData(PromotionStatus.Active)]
    [InlineData(PromotionStatus.Scheduled)]
    [InlineData(PromotionStatus.Expired)]
    public void InsideItsWindow_PublishableStatusesAreVisible(string status)
    {
        // Visibility is deliberately not "status == Active": that would make a
        // promotion invisible until the maintenance job happened to run, so the
        // window is evaluated per request and status only decides eligibility.
        Assert.True(VisibleAt(WithStatus(status), Now));
    }

    [Theory]
    [InlineData(PromotionStatus.Draft)]
    [InlineData(PromotionStatus.Archived)]
    public void DraftAndArchivedAreNeverVisible(string status) =>
        Assert.False(VisibleAt(WithStatus(status), Now));

    [Fact]
    public void AnArchivedPromotionStaysHiddenEvenInsideItsWindow()
    {
        // The point of archiving: the row and its image survive, the storefront
        // does not show it.
        var archived = WithStatus(PromotionStatus.Archived);

        Assert.False(VisibleAt(archived, Now));
        Assert.Equal("/images/promotions/a.png", archived.ImagePath);
    }

    [Fact]
    public void BeforeTheWindowOpens_ItIsNotVisible_ToTheMinute()
    {
        var promotion = WithStatus(PromotionStatus.Active);
        promotion.DateStart = Now.AddMinutes(1);
        promotion.DateEnd = Now.AddDays(2);

        Assert.False(VisibleAt(promotion, Now));
        Assert.True(VisibleAt(promotion, Now.AddMinutes(1)));
    }

    [Fact]
    public void TheLastDay_IsOnFromItsFirstMinuteToItsLast()
    {
        // The admin picks the end as a date and the form stores its midnight.
        // Read as an instant, that midnight closed the promotion as its last day
        // began: the day the shopkeeper chose never went live.
        var promotion = WithStatus(PromotionStatus.Active);
        promotion.DateStart = Today.AddDays(-5);
        promotion.DateEnd = Today;

        Assert.True(VisibleAt(promotion, Today));
        Assert.True(VisibleAt(promotion, Now));
        Assert.True(VisibleAt(promotion, Today.AddDays(1).AddTicks(-1)));
        Assert.False(VisibleAt(promotion, Today.AddDays(1)));
    }

    [Fact]
    public void ATimeStoredWithTheEnd_DoesNotCutTheDayShort()
    {
        // Through the API a client can send an end with a time; the rule is still
        // the whole day, so the storefront and the date it prints agree.
        var promotion = WithStatus(PromotionStatus.Active);
        promotion.DateEnd = Today.AddHours(9);

        Assert.True(VisibleAt(promotion, Today.AddHours(22)));
    }

    [Fact]
    public void TheDayAfterTheEnd_ItIsNotVisible()
    {
        var promotion = WithStatus(PromotionStatus.Active);
        promotion.DateStart = Now.AddDays(-3);
        promotion.DateEnd = Today.AddDays(-1);

        Assert.False(VisibleAt(promotion, Now));
    }

    // ===============================
    // STATUS
    // ===============================

    [Theory]
    [InlineData(false, -5, 5, PromotionStatus.Draft)]
    [InlineData(true, 1, 5, PromotionStatus.Scheduled)]
    [InlineData(true, -5, 5, PromotionStatus.Active)]
    // Ends today: still Active. Under the old rule it was born Expired.
    [InlineData(true, -5, 0, PromotionStatus.Active)]
    [InlineData(true, -5, -1, PromotionStatus.Expired)]
    public void TheStatus_FollowsTheSameWindow(bool publish, int startInDays, int endInDays, string expected)
    {
        var status = PromotionWindow.StatusAt(
            publish, Today.AddDays(startInDays), Today.AddDays(endInDays), Now);

        Assert.Equal(expected, status);
    }

    [Fact]
    public void TheStatusAndTheStorefront_NeverDisagreeAboutAnActivePromotion()
    {
        // They used to read different clocks against different bounds. Now a
        // published promotion is shown exactly when its derived status is Active,
        // at every hour around its last day.
        for (var end = -3; end <= 3; end++)
        {
            for (var hour = 0; hour < 24; hour += 5)
            {
                var promotion = WithStatus(PromotionStatus.Active);
                promotion.DateStart = Today.AddDays(-5);
                promotion.DateEnd = Today.AddDays(end);
                var at = Today.AddHours(hour);

                var status = PromotionWindow.StatusAt(true, promotion.DateStart, promotion.DateEnd, at);

                Assert.Equal(status == PromotionStatus.Active, VisibleAt(promotion, at));
            }
        }
    }

    [Fact]
    public void StatusIsValid_RejectsAnythingUnknown()
    {
        Assert.True(PromotionStatus.IsValid(PromotionStatus.Archived));
        Assert.False(PromotionStatus.IsValid("Deleted"));
        Assert.False(PromotionStatus.IsValid("active"));
        Assert.False(PromotionStatus.IsValid(""));
    }

    [Fact]
    public void ANewPromotionDefaultsToDraft()
    {
        // Nothing reaches the storefront by accident.
        Assert.Equal(PromotionStatus.Draft, new ItemPromotion().Status);
    }
}

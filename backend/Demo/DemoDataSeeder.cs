using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Storefront.Api.Data;
using Storefront.Api.DTOs.Store;
using Storefront.Api.Models;
using Storefront.Api.Services;

namespace Storefront.Api.Demo;

/// <summary>
/// Fills an empty database with a fictional New Zealand pharmacy.
/// </summary>
/// <remarks>
/// Everything a visitor sees in the demo comes from here: the shop's settings,
/// a catalogue covering every promotion state (active, ending soon, scheduled,
/// expired, draft, archived), a month of orders and analytics so the insights
/// screen has something to report, and the shared admin account.
/// <para>
/// Product artwork is original, generated for the demo and embedded in the
/// assembly. It is written through <see cref="IPromotionImageStorage"/> exactly as
/// an upload would be, so the demo exercises the real media path.
/// </para>
/// <para>
/// A fixed random seed keeps the generated history the same on every reset; only
/// the dates move, so the data always looks recent.
/// </para>
/// </remarks>
public static class DemoDataSeeder
{
    private const string ResourcePrefix = "DemoAssets.";
    private const string NumberAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int HistoryDays = 30;

    private static readonly string[] Categories =
    [
        "Pain & Fever",
        "Cold & Flu",
        "Vitamins & Supplements",
        "Skin Care",
        "Personal Care",
        "Baby Care",
    ];

    private static readonly string[] DeliveryCities = ["Wellington", "Lower Hutt", "Porirua"];

    private static readonly DemoProduct[] Catalogue =
    [
        new("paracetamol", "Paracetamol 500 mg — 20 tablets", "Pain & Fever",
            4.99m, 7.49m, DemoWindow.Active),
        new("ibuprofen", "Ibuprofen 200 mg — 24 tablets", "Pain & Fever",
            5.49m, 8.99m, DemoWindow.EndingSoon),
        new("cold-flu", "Cold & Flu Day/Night — 24 capsules", "Cold & Flu",
            12.99m, 17.99m, DemoWindow.Active),
        new("lozenges", "Throat Lozenges Honey & Lemon — 16 pack", "Cold & Flu",
            6.49m, 8.99m, DemoWindow.Active),
        new("nasal-spray", "Saline Nasal Spray — 30 ml", "Cold & Flu",
            7.99m, 10.99m, DemoWindow.Expired),
        new("vitamin-c", "Vitamin C 1000 mg — 60 tablets", "Vitamins & Supplements",
            14.99m, 21.99m, DemoWindow.Active),
        new("vitamin-d3", "Vitamin D3 1000 IU — 90 softgels", "Vitamins & Supplements",
            16.49m, 24.99m, DemoWindow.EndingSoon),
        new("magnesium", "Magnesium Glycinate — 120 capsules", "Vitamins & Supplements",
            24.99m, 34.99m, DemoWindow.Active),
        new("omega-3", "Omega-3 Fish Oil 1000 mg — 150 capsules", "Vitamins & Supplements",
            19.99m, 29.99m, DemoWindow.Scheduled),
        new("sunscreen", "SPF 50+ Sunscreen Lotion — 200 ml", "Skin Care",
            18.99m, 27.99m, DemoWindow.Active),
        new("moisturiser", "Gentle Moisturising Cream — 500 g", "Skin Care",
            15.99m, 22.49m, DemoWindow.Active),
        new("hand-sanitiser", "Hand Sanitiser 70% — 500 ml", "Personal Care",
            6.99m, 9.99m, DemoWindow.Archived),
        new("toothpaste", "Sensitive Toothpaste — 110 g", "Personal Care",
            5.99m, 8.49m, DemoWindow.Active),
        new("nappy-cream", "Nappy Rash Cream — 100 g", "Baby Care",
            9.99m, 13.99m, DemoWindow.Active),
        new("electrolytes", "Electrolyte Drink Mix — 10 sachets", "Cold & Flu",
            11.99m, 15.99m, DemoWindow.Draft),
        new("plasters", "First Aid Plasters — 50 assorted", "Personal Care",
            4.49m, 6.49m, DemoWindow.Scheduled),
    ];

    /// <returns>A one-line summary of what was created, for the log.</returns>
    public static async Task<string> SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var context = services.GetRequiredService<AppDbContext>();
        var options = services.GetRequiredService<IOptions<DemoOptions>>().Value;
        var hasher = services.GetRequiredService<IPasswordHasher>();
        var storage = services.GetRequiredService<IPromotionImageStorage>();

        var now = DateTime.UtcNow;
        var random = new Random(20260725);

        context.StoreSettings.Add(BuildStoreSettings(now));

        var categories = Categories.ToDictionary(
            name => name,
            name => new Category { Name = name, CreatedAt = now.AddDays(-HistoryDays - 30) });
        context.Categories.AddRange(categories.Values);

        var admin = new User
        {
            Username = options.AdminUsername,
            Email = "demo@example.com",
            PasswordHash = hasher.Hash(options.AdminPassword),
            Role = Roles.Admin,
            IsActive = true,
            CreatedAt = now.AddDays(-HistoryDays - 30),
        };
        context.Users.Add(admin);

        // Saved first so the admin has an id for the rows that reference it.
        await context.SaveChangesAsync(ct);

        var promotions = new List<ItemPromotion>();

        foreach (var product in Catalogue)
            promotions.Add(await AddPromotionAsync(context, storage, product, categories, admin, now, ct));

        await context.SaveChangesAsync(ct);

        var sellable = promotions
            .Where(p => p.Status is PromotionStatus.Active or PromotionStatus.Expired)
            .ToList();

        var ordersPerDay = AddOrders(context, sellable, now, random);
        var events = AddAnalytics(context, sellable, ordersPerDay, now, random);

        await context.SaveChangesAsync(ct);

        return $"{promotions.Count} promotions, {ordersPerDay.Values.Sum()} orders, "
               + $"{events} analytics rows, admin '{admin.Username}'";
    }

    // ===============================
    // SHOP
    // ===============================
    private static StoreSettings BuildStoreSettings(DateTime now)
    {
        var weekday = new List<OpeningRangeDto> { new() { Open = "08:30", Close = "18:00" } };

        var hours = new Dictionary<string, List<OpeningRangeDto>>
        {
            ["1"] = weekday,
            ["2"] = weekday,
            ["3"] = weekday,
            ["4"] = weekday,
            ["5"] = weekday,
            ["6"] = [new() { Open = "09:00", Close = "16:00" }],
            ["7"] = [new() { Open = "10:00", Close = "14:00" }],
        };

        return new StoreSettings
        {
            Id = 1,
            StoreName = "Harbour Lane Pharmacy",
            Tagline = "Everyday health, honest prices — a portfolio demo store.",
            PrimaryColor = "#0f766e",
            SecondaryColor = "#f59e0b",
            Address = "1 Example Lane",
            City = "Wellington",
            CountryCode = "NZ",
            TimeZone = "Pacific/Auckland",
            MapQuery = "Wellington Central, New Zealand",
            Email = "demo@example.com",
            Currency = "NZD",
            Locale = "en-NZ",
            DeliveryEnabled = true,
            PickupEnabled = true,
            DeliveryFee = 6.50m,
            MinDeliveryTotal = 40m,
            DeliveryCities = string.Join(", ", DeliveryCities),
            CollectTaxId = false,
            CollectPostalCode = true,
            OpeningHours = JsonSerializer.Serialize(hours),
            FooterText =
                "Demo store for a developer portfolio. Not a real pharmacy: no orders are "
                + "fulfilled and the data resets every few hours.",
            UpdatedAt = now,
        };
    }

    // ===============================
    // CATALOGUE
    // ===============================
    private static async Task<ItemPromotion> AddPromotionAsync(
        AppDbContext context,
        IPromotionImageStorage storage,
        DemoProduct product,
        Dictionary<string, Category> categories,
        User admin,
        DateTime now,
        CancellationToken ct)
    {
        var bytes = ReadArtwork(product.Key);
        var imagePath = await storage.WriteAsync(bytes, ".png", ct);

        var (start, end, status) = product.Window switch
        {
            DemoWindow.Active => (now.AddDays(-10), now.AddDays(20), PromotionStatus.Active),
            DemoWindow.EndingSoon => (now.AddDays(-20), now.AddDays(2), PromotionStatus.Active),
            DemoWindow.Scheduled => (now.AddDays(3), now.AddDays(30), PromotionStatus.Scheduled),
            DemoWindow.Expired => (now.AddDays(-40), now.AddDays(-5), PromotionStatus.Expired),
            DemoWindow.Draft => (now.AddDays(1), now.AddDays(20), PromotionStatus.Draft),
            _ => (now.AddDays(-60), now.AddDays(-30), PromotionStatus.Archived),
        };

        var createdAt = start.AddDays(-2);

        var asset = new MediaAsset
        {
            FilePath = imagePath,
            ContentHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
            MimeType = "image/png",
            ByteSize = bytes.Length,
            OriginalFileName = $"{product.Key}.png",
            CreatedByUserId = admin.Id,
            CreatedAt = createdAt,
            IsMissing = false,
        };

        var promotion = new ItemPromotion
        {
            Name = product.Name,
            Price = product.Price,
            PriceBefore = product.PriceBefore,
            ImagePath = imagePath,
            DateStart = start,
            DateEnd = end,
            Status = status,
            MediaAsset = asset,
            Category = categories[product.Category],
            ProductType = "default",
            CreatedByUserId = admin.Id,
            CreatedByUserName = admin.Username,
            CreatedAt = createdAt,
        };

        if (status == PromotionStatus.Archived)
        {
            promotion.ArchivedAt = end.AddDays(5);
            promotion.ArchivedByUserId = admin.Id;
        }

        context.ItemPromotions.Add(promotion);

        context.PromotionStatusHistory.Add(new PromotionStatusHistory
        {
            Promotion = promotion,
            FromStatus = null,
            ToStatus = status == PromotionStatus.Draft
                ? PromotionStatus.Draft
                : PromotionStatus.Scheduled,
            ChangedByUserId = admin.Id,
            Reason = "created",
            ChangedAt = createdAt,
        });

        if (status is PromotionStatus.Active or PromotionStatus.Expired or PromotionStatus.Archived)
        {
            context.PromotionStatusHistory.Add(new PromotionStatusHistory
            {
                Promotion = promotion,
                FromStatus = PromotionStatus.Scheduled,
                ToStatus = PromotionStatus.Active,
                Reason = "window",
                ChangedAt = start,
            });
        }

        if (status is PromotionStatus.Expired or PromotionStatus.Archived)
        {
            context.PromotionStatusHistory.Add(new PromotionStatusHistory
            {
                Promotion = promotion,
                FromStatus = PromotionStatus.Active,
                ToStatus = PromotionStatus.Expired,
                Reason = "window",
                ChangedAt = end,
            });
        }

        if (status == PromotionStatus.Archived)
        {
            context.PromotionStatusHistory.Add(new PromotionStatusHistory
            {
                Promotion = promotion,
                FromStatus = PromotionStatus.Expired,
                ToStatus = PromotionStatus.Archived,
                ChangedByUserId = admin.Id,
                Reason = "archived",
                ChangedAt = promotion.ArchivedAt!.Value,
            });
        }

        return promotion;
    }

    private static byte[] ReadArtwork(string key)
    {
        var name = $"{ResourcePrefix}{key}.png";

        using var stream = typeof(DemoDataSeeder).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Demo artwork '{name}' is not embedded.");

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    // ===============================
    // ORDERS
    // ===============================
    private static Dictionary<DateOnly, int> AddOrders(
        AppDbContext context, List<ItemPromotion> sellable, DateTime now, Random random)
    {
        var perDay = new Dictionary<DateOnly, int>();
        var numbers = new HashSet<string>();
        var today = DateOnly.FromDateTime(now);
        var minutesToday = (int)(now - today.ToDateTime(TimeOnly.MinValue)).TotalMinutes;

        for (var daysAgo = HistoryDays; daysAgo >= 0; daysAgo--)
        {
            var date = today.AddDays(-daysAgo);
            var count = daysAgo == 0 ? Math.Min(2, minutesToday / 60) : random.Next(1, 6);

            for (var i = 0; i < count; i++)
            {
                var createdAt = daysAgo == 0
                    ? now.AddMinutes(-random.Next(1, Math.Max(2, minutesToday)))
                    : date.ToDateTime(new TimeOnly(random.Next(8, 20), random.Next(0, 60)));

                var available = sellable
                    .Where(p => p.DateStart <= createdAt && p.DateEnd >= createdAt)
                    .ToList();
                if (available.Count == 0)
                    available = sellable;

                var lines = Enumerable.Range(0, random.Next(1, 4))
                    .Select(_ => available[random.Next(available.Count)])
                    .Distinct()
                    .Select(p =>
                    {
                        var quantity = random.Next(1, 4);
                        return new OrderItem
                        {
                            PromotionId = p.Id,
                            NameSnapshot = p.Name,
                            UnitPriceSnapshot = p.Price,
                            Quantity = quantity,
                            LineTotal = decimal.Round(p.Price * quantity, 2),
                        };
                    })
                    .ToList();

                var delivery = random.Next(10) < 4;
                var subtotal = lines.Sum(l => l.LineTotal);
                var fee = delivery ? 6.50m : 0m;

                context.Orders.Add(new Order
                {
                    OrderNumber = UniqueNumber(numbers, random),
                    FulfillmentType = delivery ? "delivery" : "pickup",
                    PaymentMethod = random.Next(2) == 0 ? "pix" : "onDelivery",
                    DeliveryCity = delivery ? DeliveryCities[random.Next(DeliveryCities.Length)] : null,
                    Currency = "NZD",
                    ItemsSubtotal = subtotal,
                    DeliveryFee = fee,
                    Total = subtotal + fee,
                    ItemCount = lines.Sum(l => l.Quantity),
                    CreatedAt = createdAt,
                    Items = lines,
                });
            }

            perDay[date] = count;
        }

        return perDay;
    }

    private static string UniqueNumber(HashSet<string> taken, Random random)
    {
        while (true)
        {
            var chars = new char[6];
            for (var i = 0; i < chars.Length; i++)
                chars[i] = NumberAlphabet[random.Next(NumberAlphabet.Length)];

            var candidate = new string(chars);
            if (taken.Add(candidate))
                return candidate;
        }
    }

    // ===============================
    // ANALYTICS
    // ===============================

    /// <summary>
    /// Completed days go straight into the daily rollup and today goes into the raw
    /// table, which is the split the insights queries read from.
    /// </summary>
    /// <remarks>
    /// Writing past days as raw events instead would leave the insights screen
    /// empty after every reset until the hourly rollup next ran.
    /// </remarks>
    private static int AddAnalytics(
        AppDbContext context,
        List<ItemPromotion> sellable,
        Dictionary<DateOnly, int> ordersPerDay,
        DateTime now,
        Random random)
    {
        var rows = 0;
        var today = DateOnly.FromDateTime(now);

        foreach (var (date, orders) in ordersPerDay.Where(d => d.Key < today))
        {
            var dayEnd = date.ToDateTime(TimeOnly.MaxValue);
            var cartTotal = 0;

            foreach (var promotion in sellable.Where(p => p.DateStart <= dayEnd && p.DateEnd >= dayEnd))
            {
                var views = random.Next(4, 26);
                var carts = Math.Max(1, views * random.Next(10, 31) / 100);
                cartTotal += carts;

                AddDaily(context, date, AnalyticsEventType.PromotionView, promotion.Id, views);
                AddDaily(context, date, AnalyticsEventType.AddToCart, promotion.Id, carts);
                rows += 2;
            }

            var checkouts = orders + random.Next(0, 3);
            AddDaily(context, date, AnalyticsEventType.CartView, null, Math.Max(checkouts, cartTotal / 2));
            AddDaily(context, date, AnalyticsEventType.CheckoutStarted, null, checkouts);
            AddDaily(context, date, AnalyticsEventType.WhatsAppClick, null, orders);
            rows += 3;
        }

        var minutesToday = (int)(now - today.ToDateTime(TimeOnly.MinValue)).TotalMinutes;
        if (minutesToday < 10)
            return rows;

        // The storefront's own visibility rule, compiled for entities in memory.
        var isVisible = PromotionWindow.VisibleAt(now).Compile();
        var visible = sellable.Where(isVisible).ToList();

        for (var i = 0; i < 12 && visible.Count > 0; i++)
        {
            var session = Guid.NewGuid().ToString("N");
            var promotion = visible[random.Next(visible.Count)];
            var occurredAt = now.AddMinutes(-random.Next(1, minutesToday));

            void Track(string type, int? promotionId)
            {
                context.AnalyticsEvents.Add(new AnalyticsEvent
                {
                    EventType = type,
                    PromotionId = promotionId,
                    SessionKey = session,
                    OccurredAt = occurredAt,
                });
                rows++;
            }

            Track(AnalyticsEventType.PromotionView, promotion.Id);

            if (i % 3 != 0)
                continue;

            Track(AnalyticsEventType.AddToCart, promotion.Id);
            Track(AnalyticsEventType.CartView, null);

            if (i % 6 != 0 || ordersPerDay.GetValueOrDefault(today) == 0)
                continue;

            Track(AnalyticsEventType.CheckoutStarted, null);
            Track(AnalyticsEventType.WhatsAppClick, null);
        }

        return rows;
    }

    private static void AddDaily(
        AppDbContext context, DateOnly date, string type, int? promotionId, int count) =>
        context.AnalyticsDaily.Add(new AnalyticsDaily
        {
            StatDate = date,
            EventType = type,
            PromotionId = promotionId,
            EventCount = count,
            // Per-promotion events repeat within a visit; the checkout steps are
            // one per visit, which keeps the funnel's handoffs equal to orders.
            UniqueSessions = promotionId == null ? count : Math.Max(1, count * 3 / 4),
        });

    private enum DemoWindow
    {
        Active,
        EndingSoon,
        Scheduled,
        Expired,
        Draft,
        Archived,
    }

    private sealed record DemoProduct(
        string Key, string Name, string Category, decimal Price, decimal PriceBefore, DemoWindow Window);
}

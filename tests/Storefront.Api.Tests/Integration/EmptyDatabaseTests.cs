using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Storefront.Api.Data;
using Storefront.Api.DTOs.Store;
using Storefront.Api.Localization;
using Storefront.Api.Services;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// The paths that only run against empty tables: a new shop's first boot, and a
/// settings service with no row to read.
/// </summary>
/// <remarks>
/// The shared database was seeded by the first host and can never be empty
/// again, so each test here gets a database of its own.
/// </remarks>
[Collection(ApiCollection.Name)]
public class EmptyDatabaseTests
{
    private readonly ApiFixture _fixture;

    public EmptyDatabaseTests(ApiFixture fixture) => _fixture = fixture;

    private static ServiceProvider Services(string connectionString, Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddDbContext<AppDbContext>(o => o.UseMySql(connectionString, ServerVersion.Parse("8.0")));
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton(EnabledLanguages.FromSetting(settings.GetValueOrDefault(EnabledLanguages.SettingName)));

        return services.BuildServiceProvider();
    }

    // ===============================
    // SEEDER
    // ===============================

    [SkippableFact]
    public async Task ANewShop_StartsWithItsOwnIdentity_FromTheEnvironment()
    {
        // A fresh deployment for a new shop arrives presentable, without anyone
        // opening the admin screen first.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        await using var provider = Services(await _fixture.CreateFreshDatabaseAsync(), new()
        {
            ["Store:Name"] = "Farmacia Nova",
            ["Store:Currency"] = "nzd",
            ["Store:Locale"] = "en-NZ",
            ["Store:CountryCode"] = "nz",
            ["Store:TimeZone"] = "Pacific/Auckland",
            ["Store:WhatsAppNumber"] = "6421000000",
            ["Store:LogoUrl"] = "/logoFarma.jpg",
            ["Store:Address"] = "  12 Queen Street ",
            ["Store:City"] = "Auckland",
            ["Store:MapQuery"] = "-36.8485,174.7633",
            ["Store:Phone"] = "+64 9 300 0000",
            ["Store:Email"] = "contact@farmacia.example",
            ["AdminSeed:Username"] = "owner",
            ["AdminSeed:Password"] = "first-boot-password",
            ["AdminSeed:Email"] = "owner@example.com",
        });

        await DatabaseSeeder.SeedAsync(provider);

        // Running again must not undo anything an operator has since changed.
        await DatabaseSeeder.SeedAsync(provider);

        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var settings = await db.StoreSettings.SingleAsync();
        Assert.Equal("Farmacia Nova", settings.StoreName);
        Assert.Equal("NZD", settings.Currency);
        Assert.Equal("en-NZ", settings.Locale);
        Assert.Equal("NZ", settings.CountryCode);
        Assert.Equal("Pacific/Auckland", settings.TimeZone);
        Assert.Equal("6421000000", settings.WhatsAppNumber);
        Assert.Equal("/logoFarma.jpg", settings.LogoUrl);

        // How to reach it, trimmed as the admin screen would store it.
        Assert.Equal("12 Queen Street", settings.Address);
        Assert.Equal("Auckland", settings.City);
        Assert.Equal("-36.8485,174.7633", settings.MapQuery);
        Assert.Equal("+64 9 300 0000", settings.Phone);
        Assert.Equal("contact@farmacia.example", settings.Email);

        Assert.Equal(5, await db.Categories.CountAsync());
        Assert.Equal("owner", (await db.Users.SingleAsync()).Username);
    }

    [SkippableFact]
    public async Task ANewShopsContact_SkipsWhatTheAdminScreenWouldRefuse_AndKeepsTheRest()
    {
        // A typo in the environment must not cost the shop its whole settings
        // row: an address over the column's length would otherwise fail the
        // insert, and the storefront would boot with the built-in defaults.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        await using var provider = Services(await _fixture.CreateFreshDatabaseAsync(), new()
        {
            ["Store:Name"] = "Farmacia Com Erros",
            ["Store:Address"] = new string('x', 201),
            ["Store:Phone"] = "(45) 3541-0000",
            ["Store:Email"] = "not an e-mail",
            ["Store:City"] = "   ",
        });

        await DatabaseSeeder.SeedAsync(provider);

        using var scope = provider.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<AppDbContext>().StoreSettings.SingleAsync();

        Assert.Equal("Farmacia Com Erros", settings.StoreName);
        Assert.Null(settings.Address);
        Assert.Null(settings.Email);
        Assert.Null(settings.City);
        Assert.Equal("(45) 3541-0000", settings.Phone);
    }

    [SkippableTheory]
    [InlineData("en", null, "en-NZ")] // the enabled language it means, as this deployment spells it
    [InlineData(null, "en-NZ", "en-NZ")] // no STORE_LOCALE, Portuguese not enabled: the default
    [InlineData("pt-BR", "en-NZ", "en-NZ")] // a language this deployment does not offer
    public async Task ANewShopsLanguage_IsOneThisDeploymentOffers(
        string? storeLocale, string? enabledLocales, string expected)
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        await using var provider = Services(await _fixture.CreateFreshDatabaseAsync(), new()
        {
            ["Store:Locale"] = storeLocale,
            [EnabledLanguages.SettingName] = enabledLocales,
        });

        await DatabaseSeeder.SeedAsync(provider);

        using var scope = provider.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<AppDbContext>().StoreSettings.SingleAsync();
        Assert.Equal(expected, settings.Locale);
    }

    [SkippableFact]
    public async Task WithNoAdminConfigured_NoDefaultLoginIsCreated()
    {
        // An application with no login is a smaller problem than one whose
        // default login everybody knows.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        await using var provider = Services(await _fixture.CreateFreshDatabaseAsync(), new());

        await DatabaseSeeder.SeedAsync(provider);

        using var scope = provider.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.AnyAsync());
    }

    [SkippableFact]
    public async Task AnUnreachableDatabase_DoesNotStopStartup()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        await using var provider = Services(
            "server=127.0.0.1;port=1;database=none;user=x;password=y;Connect Timeout=2", new());

        // Logged, not thrown: the storefront stays useful mid-migration.
        await DatabaseSeeder.SeedAsync(provider);
    }

    // ===============================
    // SETTINGS WITH NO ROW
    // ===============================

    private static StoreSettingsService SettingsService(IServiceProvider scoped, IConfiguration configuration)
    {
        var db = scoped.GetRequiredService<AppDbContext>();

        return new StoreSettingsService(
            db,
            new MemoryVersionedCache(),
            new AuditLogger(db, NullLogger<AuditLogger>.Instance),
            configuration,
            NullLogger<StoreSettingsService>.Instance,
            EnabledLanguages.FromSetting(null),
            new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
                Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
                NullLoggerFactory.Instance)),
            Microsoft.Extensions.Options.Options.Create(new Storefront.Api.Options.StorageOptions()));
    }

    [SkippableFact]
    public async Task WithNoSettingsRow_TheBuiltInDefaultsAreServed_AndTheFirstSaveCreatesIt()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            // Also live: it wins over whatever is saved.
            ["Store:WhatsAppNumber"] = "5514999990000",
        }).Build();

        await using var provider = Services(await _fixture.CreateFreshDatabaseAsync(), new());
        using var scope = provider.CreateScope();
        var service = SettingsService(scope.ServiceProvider, configuration);

        var defaults = await service.GetAsync();
        Assert.False(string.IsNullOrWhiteSpace(defaults.StoreName));
        Assert.Equal("5514999990000", defaults.WhatsAppNumber);

        var entity = await service.GetEntityAsync();
        Assert.Equal(defaults.StoreName, entity.StoreName);

        var saved = await service.UpdateAsync(
            new StoreSettingsUpdateDto
            {
                StoreName = "Primeira gravacao",
                Currency = "BRL",
                Locale = "pt-BR",
                CountryCode = "BR",
                TimeZone = "America/Sao_Paulo",
                PrimaryColor = "#0d6efd",
                SecondaryColor = "#6c757d",
                WhatsAppNumber = "5514988887777",
                MinDeliveryTotal = 30,
                DeliveryFee = 8,
            },
            userId: 1,
            userName: "admin");

        Assert.Equal("Primeira gravacao", saved.StoreName);

        // The screen echoes what the storefront will actually use.
        Assert.Equal("5514999990000", saved.WhatsAppNumber);
        Assert.True(saved.WhatsAppNumberIsManagedByEnvironment);

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal("Primeira gravacao", (await db.StoreSettings.SingleAsync()).StoreName);
    }

    [SkippableTheory]
    [InlineData("{not json")]
    // Valid JSON that deserialises to nothing: what a script writing a null
    // through a JSON encoder leaves behind.
    [InlineData("null")]
    public async Task CorruptOpeningHours_ReadAsNoHours_NotAsACrash(string stored)
    {
        // A hand-edited row must not take the whole storefront header down.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        var connection = await _fixture.CreateFreshDatabaseAsync();
        await using var provider = Services(connection, new());
        await DatabaseSeeder.SeedAsync(provider);

        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.StoreSettings.ExecuteUpdateAsync(s => s.SetProperty(x => x.OpeningHours, stored));

        var settings = await SettingsService(scope.ServiceProvider, new ConfigurationBuilder().Build()).GetAsync();

        Assert.Empty(settings.OpeningHours);
    }

    // ===============================
    // THE SHOP'S CLOCK
    // ===============================

    [SkippableFact]
    public async Task TheShopClock_ReadsTheShopsZone_AndUtcBeforeThereIsAShop()
    {
        // Statuses, the sweep and the alerts read promotion windows on this clock.
        // Kiritimati is UTC+14, so its date differs from UTC's for most of every
        // day: a clock that quietly fell back to UTC would show here, at any hour,
        // where the other tests only notice in the hours the two dates differ.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        await using var provider = Services(await _fixture.CreateFreshDatabaseAsync(), new()
        {
            ["Store:TimeZone"] = "Pacific/Kiritimati",
        });

        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var noShop = await ShopClock.NowAsync(db);
        Assert.InRange(noShop, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));

        await DatabaseSeeder.SeedAsync(provider);

        var shop = await ShopClock.NowAsync(db);
        var expected = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Pacific/Kiritimati"));

        Assert.InRange(shop, expected.AddMinutes(-1), expected.AddMinutes(1));
        Assert.InRange((shop - DateTime.UtcNow).TotalHours, 13.9, 14.1);
    }
}

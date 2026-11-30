using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Storefront.Api.DTOs.Store;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// The language of the API's messages, and ENABLED_LOCALES deciding which
/// languages a deployment offers.
/// </summary>
[Collection(ApiCollection.Name)]
public class LanguageTests
{
    private readonly ApiFixture _fixture;

    public LanguageTests(ApiFixture fixture) => _fixture = fixture;

    /// <summary>Sends this Accept-Language from now on, written as a browser writes it.</summary>
    private static void Speak(HttpClient client, string acceptLanguage)
    {
        client.DefaultRequestHeaders.Remove("Accept-Language");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", acceptLanguage);
    }

    private static StoreSettingsUpdateDto Settings(string locale = "pt-BR", string storeName = "Loja de Teste") => new()
    {
        StoreName = storeName,
        PrimaryColor = "#0d6efd",
        SecondaryColor = "#198754",
        CountryCode = "BR",
        TimeZone = "America/Sao_Paulo",
        Currency = "BRL",
        Locale = locale,
        DeliveryEnabled = true,
        PickupEnabled = true,
        DeliveryFee = 8m,
        MinDeliveryTotal = 30m,
    };

    /// <summary>The first message of a validation problem, as the admin screen reads it.</summary>
    private static async Task<string> FirstValidationErrorAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return problem.RootElement.GetProperty("errors").EnumerateObject().First().Value[0].GetString()!;
    }

    [SkippableFact]
    public async Task ARefusal_IsWorded_InTheLanguageTheRequestAsksFor()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var portuguese = await admin.GetAsync("/api/v1/item-promotions?status=Deleted");
        Speak(admin, "en-NZ");
        var english = await admin.GetAsync("/api/v1/item-promotions?status=Deleted");
        Speak(admin, "en-AU, en;q=0.8");
        var anyEnglish = await admin.GetAsync("/api/v1/item-promotions?status=Deleted");

        // No Accept-Language: the deployment's default, the first one enabled.
        Assert.Equal("Status inválido.", await portuguese.Content.ReadAsStringAsync());
        Assert.Equal("Invalid status.", await english.Content.ReadAsStringAsync());
        Assert.Equal("Invalid status.", await anyEnglish.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task ValidationMessages_AreTranslatedToo_EvenForAnAttributeWrittenWithoutOne()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        // [Required(ErrorMessage = ...)] on the category's name.
        Speak(admin, "en-NZ");
        var namedCategory = await admin.PostAsJsonAsync("/api/v1/categories", new { name = "" });

        // A bare [MaxLength(100)] on the shop's name: .NET's own sentence, in
        // English whatever the shop's language, before DefaultValidationMessages.
        var longName = Settings(storeName: new string('x', 101));
        Speak(admin, "pt-BR");
        var portuguese = await admin.PutAsJsonAsync("/api/v1/store-settings", longName);
        Speak(admin, "en-NZ");
        var english = await admin.PutAsJsonAsync("/api/v1/store-settings", longName);

        Assert.Equal(HttpStatusCode.BadRequest, namedCategory.StatusCode);
        Assert.Equal("The category name is required.", await FirstValidationErrorAsync(namedCategory));
        Assert.Equal("Use no máximo 100 caracteres.", await FirstValidationErrorAsync(portuguese));
        Assert.Equal("Use at most 100 characters.", await FirstValidationErrorAsync(english));
    }

    [SkippableFact]
    public async Task ABodyThatDoesNotParse_IsAnInvalidValue_NotSystemTextJsonsEnglish()
    {
        // A cleared number field arrives as "": System.Text.Json's own message
        // named System.Decimal and a byte position, in English, to a shopkeeper.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);
        Speak(admin, "en-NZ");

        // camelCase, as the storefront sends it.
        var body = JsonSerializer.Serialize(Settings(), new JsonSerializerOptions(JsonSerializerDefaults.Web))
            .Replace("\"deliveryFee\":8", "\"deliveryFee\":\"\"", StringComparison.Ordinal);
        Assert.Contains("\"deliveryFee\":\"\"", body, StringComparison.Ordinal);
        var response = await admin.PutAsync(
            "/api/v1/store-settings", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = problem.RootElement.GetProperty("errors");
        Assert.Equal("Invalid value.", errors.GetProperty("$.deliveryFee")[0].GetString());
        Assert.DoesNotContain("System.", errors.GetRawText(), StringComparison.Ordinal);
    }

    [SkippableFact]
    public async Task TheModelBinder_SpeaksTheRequestsLanguageToo()
    {
        // A form field that is not a number: .NET's "The value 'abc' is not valid
        // for Price." before, in English whatever the shop's language.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var form = new MultipartFormDataContent
        {
            { new StringContent("Teste"), "Name" },
            { new StringContent("abc"), "Price" },
        };
        var response = await admin.PostAsync("/api/v1/item-promotions", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("O valor 'abc' é inválido.", problem.RootElement.GetProperty("errors").GetProperty("Price")[0].GetString());
    }

    [SkippableFact]
    public async Task TheLanguageDecides_HowAnUploadSizeIsWritten_NotHowAPriceIsRead()
    {
        // The UI culture follows the request; the culture that parses a price
        // stays invariant (FormCultureTests), so English cannot make 3.00 into 300.
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);
        Speak(admin, "en-NZ");

        // Just over 5 MB: a file the size check names, inside a request small
        // enough to be read at all.
        var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(new byte[(5 * 1024 * 1024) + 10_000]), "Image", "big.png" },
        };
        var response = await admin.PutAsync("/api/v1/item-promotions/1/image", form);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("The image is 5.1 MB; the limit is 5 MB.", await response.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task TheSettings_ListTheEnabledLanguages_AndRefuseAnyOther()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");
        using var admin = await TestData.AdminClientAsync(_fixture);

        var settings = await admin.GetFromJsonAsync<StoreSettingsDto>("/api/v1/store-settings");
        var french = await admin.PutAsJsonAsync("/api/v1/store-settings", Settings(locale: "fr-FR"));
        var lowerCase = await admin.PutAsJsonAsync("/api/v1/store-settings", Settings(locale: "en-nz"));
        var saved = await lowerCase.Content.ReadFromJsonAsync<StoreSettingsDto>();
        (await admin.PutAsJsonAsync("/api/v1/store-settings", Settings())).EnsureSuccessStatusCode();

        Assert.Equal(["pt-BR", "en-NZ"], settings!.EnabledLocales);
        Assert.Equal(HttpStatusCode.BadRequest, french.StatusCode);
        Assert.Equal(
            "Idioma não habilitado: fr-FR. Use um destes: pt-BR, en-NZ.",
            await french.Content.ReadAsStringAsync());
        // Stored as the deployment spells it.
        Assert.Equal("en-NZ", saved!.Locale);
    }

    [SkippableFact]
    public async Task ADeploymentWithOneLanguage_OffersOnlyThat_ToEveryone()
    {
        Skip.IfNot(_fixture.DockerAvailable, "Docker is not available.");

        // The shop was set to English on the default deployment...
        using (var admin = await TestData.AdminClientAsync(_fixture))
            (await admin.PutAsJsonAsync("/api/v1/store-settings", Settings(locale: "en-NZ"))).EnsureSuccessStatusCode();

        // ...and this one runs with ENABLED_LOCALES=pt-BR.
        using var portugueseOnly = _fixture.WithWebHostBuilder(builder =>
            builder.UseSetting("Localization:EnabledLocales", "pt-BR"));

        try
        {
            using var client = portugueseOnly.CreateClient();
            Speak(client, "en-NZ");

            var settings = await client.GetFromJsonAsync<StoreSettingsDto>("/api/v1/store-settings");
            var token = await LoginHelper.GetAccessTokenAsync(client);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var refusal = await client.GetAsync("/api/v1/item-promotions?status=Deleted");

            Assert.Equal(["pt-BR"], settings!.EnabledLocales);
            // A language since disabled reads as the default.
            Assert.Equal("pt-BR", settings.Locale);
            // Asked in English, answered in the only language offered.
            Assert.Equal("Status inválido.", await refusal.Content.ReadAsStringAsync());
        }
        finally
        {
            using var admin = await TestData.AdminClientAsync(_fixture);
            (await admin.PutAsJsonAsync("/api/v1/store-settings", Settings())).EnsureSuccessStatusCode();
        }
    }
}

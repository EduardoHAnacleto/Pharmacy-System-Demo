using Microsoft.Net.Http.Headers;
using Storefront.Api.Localization;
using Xunit;

namespace Storefront.Api.Tests.Unit;

/// <summary>ENABLED_LOCALES, read and applied.</summary>
public class EnabledLanguagesTests
{
    private static IList<StringWithQualityHeaderValue> Accept(string header) =>
        StringWithQualityHeaderValue.ParseList([header]);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" , ")]
    public void Unset_EnablesEveryLanguageThereAreTranslationsFor(string? setting)
    {
        var languages = EnabledLanguages.FromSetting(setting);

        Assert.Equal(EnabledLanguages.Supported, languages.Enabled);
        Assert.Equal("pt-BR", languages.Default);
    }

    [Fact]
    public void TheList_KeepsItsOrder_InCanonicalSpelling_WithoutRepeats()
    {
        var languages = EnabledLanguages.FromSetting(" EN-nz , pt-br,en-NZ ");

        Assert.Equal(["en-NZ", "pt-BR"], languages.Enabled);
        Assert.Equal("en-NZ", languages.Default);
    }

    [Fact]
    public void ALanguageWithNoTranslations_StopsTheApi_NamingItAndTheChoices()
    {
        // A typo would otherwise run the shop with one language fewer than intended.
        var error = Assert.Throws<InvalidOperationException>(() => EnabledLanguages.FromSetting("pt-BR,en-ZN"));

        Assert.Contains("en-ZN", error.Message, StringComparison.Ordinal);
        Assert.Contains("pt-BR, en-NZ", error.Message, StringComparison.Ordinal);
        Assert.Contains(EnabledLanguages.SettingName, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AShopsLanguage_IsKeptWhileEnabled_AndReadsAsTheDefaultOnceItIsNot()
    {
        var onlyEnglish = EnabledLanguages.FromSetting("en-NZ");

        Assert.Equal("en-NZ", onlyEnglish.Effective("EN-NZ"));
        Assert.Equal("en-NZ", onlyEnglish.Effective("pt-BR"));
        Assert.Null(onlyEnglish.Find("pt-BR"));
    }

    [Theory]
    [InlineData("en-AU", "en-NZ")]
    [InlineData("en", "en-NZ")]
    [InlineData(" pt ", "pt-BR")]
    [InlineData("fr-FR", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void AStoredLanguage_IsMatchedByItsLanguage_WhenItsRegionIsNotEnabled(string? stored, string? expected)
    {
        // Stored as written before the list existed: an en-AU shop is English,
        // not the default.
        var languages = EnabledLanguages.FromSetting(null);

        Assert.Equal(expected, languages.Match(stored));
        Assert.Equal(expected ?? "pt-BR", languages.Effective(stored));
    }

    [Theory]
    [InlineData("en-NZ", "en-NZ")]
    [InlineData("en-AU,en;q=0.9", "en-NZ")] // by language when the region is not enabled
    [InlineData("fr-FR, pt;q=0.5, en;q=0.8", "en-NZ")] // the most preferred one we have
    [InlineData("pt-PT", "pt-BR")]
    [InlineData("fr-FR", "pt-BR")] // nothing we have: the default
    [InlineData("*", "pt-BR")]
    [InlineData("en-NZ;q=0, pt-BR;q=0.1", "pt-BR")] // q=0 means "not this one"
    [InlineData("", "pt-BR")]
    public void ARequest_GetsItsMostPreferredEnabledLanguage(string header, string expected)
    {
        var languages = EnabledLanguages.FromSetting("pt-BR,en-NZ");

        Assert.Equal(expected, languages.ForAcceptLanguage(Accept(header)).Name);
    }

    [Fact]
    public void ARequest_NeverGetsALanguageThisDeploymentDoesNotOffer()
    {
        var onlyPortuguese = EnabledLanguages.FromSetting("pt-BR");

        Assert.Equal("pt-BR", onlyPortuguese.ForAcceptLanguage(Accept("en-NZ")).Name);
    }
}

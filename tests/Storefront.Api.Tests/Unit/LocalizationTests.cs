using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Storefront.Api.Localization;
using Xunit;

namespace Storefront.Api.Tests.Unit;

/// <summary>
/// Every sentence the API sends to a person is translated, and none is sent
/// without going through the translations.
/// </summary>
/// <remarks>
/// The Portuguese sentence in the code is the lookup key (see SharedResource),
/// so these read the source: a sentence edited after it was translated has lost
/// its English, and nothing at runtime says so - the English shop simply reads
/// Portuguese.
/// </remarks>
public partial class LocalizationTests
{
    private static readonly string Backend = FindBackend();

    /// <summary>A localizer lookup with a plain literal key: <c>_localizer["..."</c>.</summary>
    [GeneratedRegex("""_?localizer\[\s*"((?:[^"\\]|\\.)*)"(?=\s*[,\]])""")]
    private static partial Regex LocalizerKey();

    /// <summary>An interpolated key can never match a translation.</summary>
    [GeneratedRegex("""_?localizer\[\s*\$""")]
    private static partial Regex InterpolatedKey();

    /// <summary>A refusal or an alert written straight into the response.</summary>
    // Verbatim, not raw: the pattern ends in a quote, which a raw literal's
    // closing delimiter would swallow.
    [GeneratedRegex(@"\b(BadRequest|Unauthorized|NotFound|Conflict|UnprocessableEntity|Rejected|BadRequestObjectResult|ObjectResult)\(\s*\$?@?""|\b(Message|Title|Detail)\s*=\s*\$?@?""|\bTryAddModelError\([^,]*,\s*\$?@?""")]
    private static partial Regex WrittenOut();

    /// <summary>
    /// Written-out text that is not for the shop's visitors or shopkeepers:
    /// relative path, then the line as it reads, trimmed.
    /// </summary>
    private static readonly HashSet<string> NotForPeople =
    [
        // The Swagger document's own name, for developers reading the API reference.
        "Program.cs: Title = \"Storefront API\",",
    ];

    private static string FindBackend()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "backend", "Storefront.Api.csproj")))
            dir = dir.Parent;

        return Path.Combine(dir!.FullName, "backend");
    }

    private static IEnumerable<string> SourceFiles()
    {
        var excluded = new[] { "bin", "obj", "Migrations" };

        return Directory.EnumerateFiles(Backend, "*.cs", SearchOption.AllDirectories)
            .Where(path => !Path.GetRelativePath(Backend, path)
                .Split(Path.DirectorySeparatorChar)
                .Any(part => excluded.Contains(part)));
    }

    private static Dictionary<string, string> English() =>
        XDocument.Load(Path.Combine(Backend, "Resources", "SharedResource.en.resx"))
            .Root!.Elements("data")
            .ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value);

    /// <summary>Every key the code looks up: localizer calls, validation messages, the defaults.</summary>
    private static SortedSet<string> KeysInTheCode()
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var file in SourceFiles())
        {
            // The literal as C# reads it: \" is a quote, \\ a backslash.
            foreach (Match match in LocalizerKey().Matches(File.ReadAllText(file)))
                keys.Add(match.Groups[1].Value.Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal));
        }

        var attributes = typeof(SharedResource).Assembly.GetTypes()
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .SelectMany(property => property.GetCustomAttributes<ValidationAttribute>());

        foreach (var attribute in attributes)
        {
            if (attribute.ErrorMessage != null)
                keys.Add(attribute.ErrorMessage);
        }

        foreach (var message in DefaultValidationMessages.All)
            keys.Add(message);

        return keys;
    }

    private static string[] Placeholders(string text) =>
        [.. Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Order(StringComparer.Ordinal)];

    [Fact]
    public void EveryMessageInTheCode_HasAnEnglishTranslation()
    {
        var english = English();
        var keys = KeysInTheCode();

        Assert.True(keys.Count > 40, $"only {keys.Count} keys found: is the scan still reading the code?");

        var untranslated = keys.Where(key => !english.ContainsKey(key)).ToList();
        Assert.Empty(untranslated);
    }

    [Fact]
    public void EveryTranslation_IsOfAMessageTheCodeStillSends()
    {
        // A sentence reworded in the code leaves its old entry behind here.
        var keys = KeysInTheCode();

        var orphaned = English().Keys.Where(key => !keys.Contains(key)).ToList();
        Assert.Empty(orphaned);
    }

    [Fact]
    public void EveryTranslation_KeepsEachValueItShows()
    {
        var mismatched = English()
            .Where(pair => !Placeholders(pair.Key).SequenceEqual(Placeholders(pair.Value)))
            .ToList();
        Assert.Empty(mismatched);
    }

    [Fact]
    public void NoMessage_IsWrittenOutWithoutTheTranslations()
    {
        var offenders = SourceFiles()
            .SelectMany(file => File.ReadLines(file).Select((line, i) => (file, line, number: i + 1)))
            .Where(l => WrittenOut().IsMatch(l.line) || InterpolatedKey().IsMatch(l.line))
            .Where(l => !NotForPeople.Contains($"{Path.GetRelativePath(Backend, l.file)}: {l.line.Trim()}"))
            .Select(l => $"{Path.GetRelativePath(Backend, l.file)}:{l.number}: {l.line.Trim()}");

        Assert.Empty(offenders);
    }

    [Fact]
    public void TheTranslationsAreFound_InTheLanguageOfTheRequest()
    {
        // The resource's name has to line up with SharedResource's namespace and
        // the Resources folder; a mismatch fails silently, as Portuguese everywhere.
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance);
        var localizer = factory.Create(typeof(SharedResource));
        var previous = CultureInfo.CurrentUICulture;

        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-NZ");
            Assert.Equal("Session expired.", localizer["Sessão expirada."].Value);
            Assert.Equal(
                "There is already a category called \"Higiene\".",
                localizer["Já existe uma categoria chamada \"{0}\".", "Higiene"].Value);

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pt-BR");
            Assert.Equal("Sessão expirada.", localizer["Sessão expirada."].Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}

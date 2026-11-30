using System.Globalization;
using Microsoft.Net.Http.Headers;

namespace Storefront.Api.Localization
{
    /// <summary>
    /// The languages this deployment offers, chosen by whoever runs it:
    /// <c>ENABLED_LOCALES</c> in .env, read as <c>Localization:EnabledLocales</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// They decide three things: which language a shop may be set to (the admin's
    /// list, and what the API accepts), which language a request's messages come
    /// back in (<see cref="ForAcceptLanguage"/>), and what the storefront falls
    /// back to. The first one listed is the default.
    /// </para>
    /// <para>
    /// Only languages with translations can be enabled. A typo - <c>en-ZN</c> -
    /// stops the API at startup with the reason, rather than quietly running with
    /// one language fewer than whoever wrote it believes.
    /// </para>
    /// </remarks>
    public sealed class EnabledLanguages
    {
        /// <summary>The configuration key; <c>Localization__EnabledLocales</c> in the environment.</summary>
        public const string SettingName = "Localization:EnabledLocales";

        /// <summary>
        /// Every language the API has messages for (Resources/SharedResource.*.resx;
        /// Portuguese is the text in the code itself). The storefront's
        /// SUPPORTED_LOCALES, in frontend/src/i18n/index.ts, must list the same.
        /// </summary>
        public static readonly IReadOnlyList<string> Supported = ["pt-BR", "en-NZ"];

        private readonly Dictionary<string, CultureInfo> _cultures;

        private EnabledLanguages(IReadOnlyList<string> enabled)
        {
            Enabled = enabled;
            _cultures = enabled.ToDictionary(
                locale => locale, CultureInfo.GetCultureInfo, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>The enabled locales, in the order given; the first is the default.</summary>
        public IReadOnlyList<string> Enabled { get; }

        /// <summary>The language of anything that names none, and of a shop whose own was disabled.</summary>
        public string Default => Enabled[0];

        /// <summary>
        /// Reads the setting: a comma-separated list, in any case. Empty or absent
        /// enables every supported language.
        /// </summary>
        /// <exception cref="InvalidOperationException">A listed language has no translations.</exception>
        public static EnabledLanguages FromSetting(string? value)
        {
            var requested = (value ?? string.Empty).Split(
                ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (requested.Length == 0)
                return new EnabledLanguages(Supported);

            var enabled = new List<string>();

            foreach (var locale in requested)
            {
                var known = Supported.FirstOrDefault(
                    s => string.Equals(s, locale, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException(
                        $"{SettingName} lists \"{locale}\", which has no translations. " +
                        $"Use one or more of: {string.Join(", ", Supported)}.");

                if (!enabled.Contains(known))
                    enabled.Add(known);
            }

            return new EnabledLanguages(enabled);
        }

        /// <summary>The enabled spelling of <paramref name="locale"/>, or null when it is not enabled.</summary>
        public string? Find(string? locale) =>
            Enabled.FirstOrDefault(l => string.Equals(l, locale, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// The enabled language <paramref name="locale"/> means: itself, or else the
        /// enabled one in the same language (<c>en-AU</c> and plain <c>en</c> mean
        /// <c>en-NZ</c>); null when none is.
        /// </summary>
        /// <remarks>
        /// A shop's language could be stored as written before the list existed -
        /// from STORE_LOCALE, or from an API that took any tag - and the storefront
        /// matched it by language. Matching only exact tags turned an <c>en-AU</c>
        /// shop Portuguese, and the next save of any setting made that permanent.
        /// </remarks>
        public string? Match(string? locale)
        {
            if (string.IsNullOrWhiteSpace(locale))
                return null;

            var language = locale.Trim().Split('-')[0];

            return Find(locale.Trim()) ?? Enabled.FirstOrDefault(
                l => string.Equals(l.Split('-')[0], language, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>A shop's stored language while it (or its language) is enabled; the default once it is not.</summary>
        public string Effective(string? locale) => Match(locale) ?? Default;

        /// <summary>
        /// The language a request's messages are written in: the most preferred
        /// enabled one in its Accept-Language, matched exactly or by language alone
        /// (<c>en-AU</c> gets <c>en-NZ</c>); the default when it names none.
        /// </summary>
        public CultureInfo ForAcceptLanguage(IEnumerable<StringWithQualityHeaderValue> accepted)
        {
            // OrderByDescending is stable: equal preferences keep the client's order.
            foreach (var entry in accepted.Where(a => a.Quality is not 0).OrderByDescending(a => a.Quality ?? 1))
            {
                var tag = entry.Value.Value;
                if (string.IsNullOrEmpty(tag) || tag == "*")
                    continue;

                var match = Match(tag);
                if (match != null)
                    return _cultures[match];
            }

            return _cultures[Default];
        }
    }
}

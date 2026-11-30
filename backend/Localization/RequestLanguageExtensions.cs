using System.Globalization;

namespace Storefront.Api.Localization
{
    /// <summary>The language each request's messages are written in.</summary>
    public static class RequestLanguageExtensions
    {
        /// <summary>
        /// Sets the request's UI culture - the language IStringLocalizer and the
        /// validation messages use - from its Accept-Language, among the enabled
        /// languages. The storefront sends the language its page is in.
        /// </summary>
        /// <remarks>
        /// Only the UI culture. <see cref="CultureInfo.CurrentCulture"/> is how this
        /// server reads a price out of a form, and it stays invariant whatever the
        /// client asks for: see the note at the top of Program.cs, and
        /// FormCultureTests. Placed after UseRequestLocalization, which pins both,
        /// so this is the one that decides the language.
        /// </remarks>
        public static IApplicationBuilder UseRequestLanguage(
            this IApplicationBuilder app, EnabledLanguages languages) =>
            app.Use(async (context, next) =>
            {
                CultureInfo.CurrentUICulture =
                    languages.ForAcceptLanguage(context.Request.GetTypedHeaders().AcceptLanguage);

                await next(context);
            });
    }
}

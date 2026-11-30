namespace Storefront.Api
{
    /// <summary>
    /// The one resource every message the API sends to a person is looked up in:
    /// <c>IStringLocalizer&lt;SharedResource&gt;</c>, and the validation attributes'
    /// <c>ErrorMessage</c>s (Program.cs).
    /// </summary>
    /// <remarks>
    /// The key is the Portuguese sentence itself, as written in the code, so
    /// Portuguese needs no file and a message reads in place where it is used.
    /// Other languages are Resources/SharedResource.&lt;language&gt;.resx, keyed by
    /// that sentence. LocalizationTests fails on a sentence used in the code that a
    /// translation is missing for - including one edited after it was translated,
    /// which would otherwise fall back to Portuguese without a word.
    /// </remarks>
    public sealed class SharedResource
    {
    }
}

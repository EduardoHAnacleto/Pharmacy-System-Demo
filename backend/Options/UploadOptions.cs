namespace Storefront.Api.Options
{
    /// <summary>
    /// How big an uploaded image may be.
    /// </summary>
    /// <remarks>
    /// <c>Uploads:MaxFileSizeBytes</c> sat in appsettings.json at 5 MB for a long
    /// time without anything reading it: the only limit was Kestrel's, hard-coded
    /// at 30 MB, so a 29 MB photo straight off a phone was accepted, held in
    /// memory to be hashed, and written to the bucket. It is the one number now:
    /// the upload endpoints refuse a larger file, and Kestrel's own request limit
    /// is derived from it.
    /// </remarks>
    public class UploadOptions
    {
        public const string SectionName = "Uploads";

        /// <summary>
        /// Room for the rest of a multipart request around the file: the boundaries
        /// and the promotion's other fields, which come to a few hundred bytes.
        /// </summary>
        public const long FormOverheadBytes = 64 * 1024;

        /// <summary>The largest image accepted, in bytes. 5 MB unless configured.</summary>
        public long MaxFileSizeBytes { get; set; } = 5 * 1024 * 1024;

        /// <summary>The largest request body any endpoint reads.</summary>
        public long MaxRequestBytes => MaxFileSizeBytes + FormOverheadBytes;
    }
}

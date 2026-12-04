namespace Storefront.Api.Options
{
    /// <summary>
    /// Where promotion images are kept, and where browsers fetch them from.
    /// </summary>
    /// <remarks>
    /// The database stores a provider-neutral path, <c>/images/promotions/&lt;guid&gt;.webp</c>,
    /// whichever provider wrote it. Only <see cref="PublicBaseUrl"/> knows the
    /// host, so moving the bucket or renaming its domain is a configuration
    /// change, never a data migration.
    /// </remarks>
    public class StorageOptions
    {
        public const string SectionName = "Storage";

        public const string LocalProvider = "Local";
        public const string S3Provider = "S3";

        /// <summary>
        /// <c>Local</c>: files under wwwroot, served by this API (the all-in-one
        /// image and the test stack). <c>S3</c>: any S3-compatible store -
        /// Cloudflare R2 in production, MinIO locally.
        /// </summary>
        public string Provider { get; set; } = LocalProvider;

        /// <summary>
        /// Public origin the stored paths are served from, e.g.
        /// <c>https://img.example.com</c> for an R2 bucket on a custom domain.
        /// Empty means the paths stay relative and resolve against whichever
        /// origin serves the page - correct for Local, where nginx proxies
        /// /images to this API.
        /// </summary>
        /// <remarks>
        /// Not the old <c>PublicBaseUrl</c> this project removed, which prefixed
        /// the API's own host and broke every URL off the Docker host. This one
        /// names a different system - the bucket's public domain - and is empty
        /// unless that system exists.
        /// </remarks>
        public string PublicBaseUrl { get; set; } = string.Empty;

        public S3StorageOptions S3 { get; set; } = new();

        public bool UsesS3 =>
            string.Equals(Provider, S3Provider, StringComparison.OrdinalIgnoreCase);
    }

    public class S3StorageOptions
    {
        /// <summary>
        /// S3 API endpoint. For R2: <c>https://&lt;account-id&gt;.r2.cloudflarestorage.com</c>,
        /// or <c>https://&lt;account-id&gt;.&lt;jurisdiction&gt;.r2.cloudflarestorage.com</c> for
        /// a bucket created in a jurisdiction (eu, fedramp, us), which answers on no
        /// other. This is the write path only; browsers never see it.
        /// </summary>
        public string ServiceUrl { get; set; } = string.Empty;

        public string Bucket { get; set; } = string.Empty;

        /// <summary>
        /// An R2 API token scoped to this one bucket with Object Read and Write,
        /// supplied as Storage__S3__AccessKeyId / Storage__S3__SecretAccessKey.
        /// </summary>
        public string AccessKeyId { get; set; } = string.Empty;

        public string SecretAccessKey { get; set; } = string.Empty;

        /// <summary>
        /// Bucket in the path rather than the host name. R2 accepts both; MinIO
        /// on localhost has no DNS for bucket subdomains.
        /// </summary>
        public bool ForcePathStyle { get; set; } = true;
    }
}

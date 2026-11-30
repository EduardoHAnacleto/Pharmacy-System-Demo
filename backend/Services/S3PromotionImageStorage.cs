using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using Storefront.Api.Options;

namespace Storefront.Api.Services
{
    /// <summary>
    /// Promotion images in an S3-compatible bucket: Cloudflare R2 in production,
    /// MinIO in the local cloud simulation.
    /// </summary>
    /// <remarks>
    /// The API writes through the S3 endpoint; browsers read from the bucket's
    /// public custom domain (<see cref="StorageOptions.PublicBaseUrl"/>), which
    /// Cloudflare caches at the edge. So the EC2 host never serves an image byte,
    /// and an image request never reaches it.
    /// <para>
    /// The object key is the stored path without its leading slash, so the same
    /// database row resolves under either provider, and moving files from disk to
    /// the bucket is a copy, not a migration.
    /// </para>
    /// </remarks>
    public sealed class S3PromotionImageStorage : IPromotionImageStorage, IDisposable
    {
        /// <summary>
        /// Every object is written once under a fresh GUID and never rewritten, so
        /// any cache - Cloudflare's or the browser's - may keep it forever.
        /// </summary>
        private const string ImmutableCacheControl = "public, max-age=31536000, immutable";

        private static readonly Dictionary<string, string> MimeByExtension =
            new(StringComparer.OrdinalIgnoreCase)
            {
                [".jpg"] = "image/jpeg",
                [".png"] = "image/png",
                [".webp"] = "image/webp",
            };

        private readonly AmazonS3Client _s3;
        private readonly string _bucket;
        private readonly bool _overHttps;
        private readonly ILogger<S3PromotionImageStorage> _logger;

        public S3PromotionImageStorage(
            IOptions<StorageOptions> options, ILogger<S3PromotionImageStorage> logger)
        {
            var s3 = options.Value.S3;

            _bucket = s3.Bucket;
            _overHttps = s3.ServiceUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            _logger = logger;

            _s3 = new AmazonS3Client(
                new BasicAWSCredentials(s3.AccessKeyId, s3.SecretAccessKey),
                new AmazonS3Config
                {
                    ServiceURL = s3.ServiceUrl,
                    ForcePathStyle = s3.ForcePathStyle,

                    // R2 rejects the integrity checksums AWSSDK.S3 adds by default
                    // since 2025; only send or check one when the operation demands it.
                    RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                    ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
                });
        }

        public async Task<string> WriteAsync(
            byte[] content, string extension, CancellationToken ct = default)
        {
            var fileName = $"{Guid.NewGuid()}{extension}";
            var storedPath = PromotionImagePaths.For(fileName);

            using var body = new MemoryStream(content, writable: false);

            var request = new PutObjectRequest
            {
                BucketName = _bucket,
                Key = KeyOf(storedPath),
                InputStream = body,
                ContentType = MimeByExtension.GetValueOrDefault(extension, "application/octet-stream"),

                // R2 does not implement the streaming SigV4 that the SDK uses for
                // the payload, nor its default checksum (Cloudflare's own .NET
                // example sets both). Unsigned payloads are only sent over HTTPS,
                // which R2 always is; MinIO on plain http keeps the signed one.
                DisablePayloadSigning = _overHttps,
                DisableDefaultChecksumValidation = true,
            };

            request.Headers.CacheControl = ImmutableCacheControl;

            await _s3.PutObjectAsync(request, ct);

            return storedPath;
        }

        public async Task<bool> ExistsAsync(string? imagePath, CancellationToken ct = default)
        {
            var key = ContainedKey(imagePath);
            if (key == null)
                return false;

            try
            {
                await _s3.GetObjectMetadataAsync(_bucket, key, ct);
                return true;
            }
            catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                return false;
            }
        }

        public async Task<byte[]?> ReadAsync(string? imagePath, CancellationToken ct = default)
        {
            var key = ContainedKey(imagePath);
            if (key == null)
                return null;

            try
            {
                using var response = await _s3.GetObjectAsync(_bucket, key, ct);
                using var buffer = new MemoryStream();

                await response.ResponseStream.CopyToAsync(buffer, ct);

                return buffer.ToArray();
            }
            catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }
        }

        public async Task DeleteAsync(string? imagePath, CancellationToken ct = default)
        {
            var key = ContainedKey(imagePath);
            if (key == null)
                return;

            // Idempotent on S3: deleting a key that is not there succeeds.
            await _s3.DeleteObjectAsync(_bucket, key, ct);
        }

        /// <summary>The object key for a stored path, or null when it is not one of ours.</summary>
        private string? ContainedKey(string? imagePath)
        {
            if (PromotionImagePaths.FileNameOf(imagePath) == null)
            {
                if (!string.IsNullOrWhiteSpace(imagePath))
                    _logger.LogWarning(
                        "Refusing to touch {ImagePath}: not inside the uploads area.", imagePath);

                return null;
            }

            return KeyOf(imagePath!);
        }

        private static string KeyOf(string storedPath) => storedPath.TrimStart('/');

        public void Dispose() => _s3.Dispose();
    }
}

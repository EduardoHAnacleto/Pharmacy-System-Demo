namespace Storefront.Api.Services
{
    /// <summary>
    /// File storage for promotion images. Knows nothing about promotions or
    /// validation — <see cref="MediaAssetService"/> owns both.
    /// </summary>
    /// <remarks>
    /// Every method takes and returns the provider-neutral stored path,
    /// <c>/images/promotions/&lt;guid&gt;&lt;ext&gt;</c>. Asynchronous throughout:
    /// on disk "does it exist" is a stat call, but on R2 it is a network round
    /// trip, and the interface has to fit the slower of the two.
    /// </remarks>
    public interface IPromotionImageStorage
    {
        /// <summary>Writes bytes under a generated name and returns the stored path.</summary>
        Task<string> WriteAsync(byte[] content, string extension, CancellationToken ct = default);

        /// <summary>Whether the file behind a stored path is present.</summary>
        Task<bool> ExistsAsync(string? imagePath, CancellationToken ct = default);

        /// <summary>Reads a stored file, or null when it is absent or out of bounds.</summary>
        Task<byte[]?> ReadAsync(string? imagePath, CancellationToken ct = default);

        /// <summary>Deletes a file, refusing anything outside the uploads area.</summary>
        Task DeleteAsync(string? imagePath, CancellationToken ct = default);
    }

    /// <summary>
    /// Stored paths that every provider shares, and the check that keeps a path
    /// inside the uploads area.
    /// </summary>
    public static class PromotionImagePaths
    {
        /// <summary>Public prefix, also the object-key prefix on S3 (without the slash).</summary>
        public const string PublicPrefix = "/images/promotions";

        public static string For(string fileName) => $"{PublicPrefix}/{fileName}";

        /// <summary>
        /// The path relative to the uploads area, e.g. <c>abc.webp</c>, or null
        /// when it does not point inside it. ImagePath comes from the database,
        /// but a value being stored there is not a reason to trust it as a path.
        /// </summary>
        public static string? FileNameOf(string? imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath))
                return null;

            var prefix = PublicPrefix + "/";
            if (!imagePath.StartsWith(prefix, StringComparison.Ordinal))
                return null;

            var fileName = imagePath[prefix.Length..];

            // A flat directory of generated names: anything that could climb out
            // of it, or reach into a subfolder, is not one of ours.
            if (fileName.Length == 0
                || fileName.Contains('/', StringComparison.Ordinal)
                || fileName.Contains('\\', StringComparison.Ordinal)
                || fileName.Contains("..", StringComparison.Ordinal))
                return null;

            return fileName;
        }
    }

    /// <summary>
    /// Images under wwwroot, served by this API. The all-in-one image and the
    /// test stack; production keeps them in R2 (<see cref="S3PromotionImageStorage"/>).
    /// </summary>
    public class LocalPromotionImageStorage : IPromotionImageStorage
    {
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<LocalPromotionImageStorage> _logger;

        public LocalPromotionImageStorage(
            IWebHostEnvironment environment, ILogger<LocalPromotionImageStorage> logger)
        {
            _environment = environment;
            _logger = logger;
        }

        /// <summary>
        /// Absolute, normalised directory that promotion images are confined to:
        /// the web root's images/promotions, or ./wwwroot's when the host resolved
        /// no web root - which it does not when wwwroot is missing at startup.
        /// </summary>
        /// <remarks>
        /// Static, so Program.cs serves the very directory this class writes to.
        /// </remarks>
        public static string UploadsRootFor(IWebHostEnvironment environment) =>
            Path.GetFullPath(Path.Combine(
                environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"),
                "images",
                "promotions"));

        private string UploadsRoot => UploadsRootFor(_environment);

        public async Task<string> WriteAsync(
            byte[] content, string extension, CancellationToken ct = default)
        {
            var uploadsFolder = UploadsRoot;
            Directory.CreateDirectory(uploadsFolder);

            // The extension comes from the detected format, never from a
            // client-supplied file name.
            var fileName = $"{Guid.NewGuid()}{extension}";

            await File.WriteAllBytesAsync(Path.Combine(uploadsFolder, fileName), content, ct);

            return PromotionImagePaths.For(fileName);
        }

        public Task<bool> ExistsAsync(string? imagePath, CancellationToken ct = default)
        {
            var resolved = ResolveContained(imagePath);

            return Task.FromResult(resolved != null && File.Exists(resolved));
        }

        public async Task<byte[]?> ReadAsync(string? imagePath, CancellationToken ct = default)
        {
            var resolved = ResolveContained(imagePath);

            if (resolved == null || !File.Exists(resolved))
                return null;

            return await File.ReadAllBytesAsync(resolved, ct);
        }

        public Task DeleteAsync(string? imagePath, CancellationToken ct = default)
        {
            var resolved = ResolveContained(imagePath);

            if (resolved != null && File.Exists(resolved))
                File.Delete(resolved);

            return Task.CompletedTask;
        }

        /// <summary>
        /// Maps a stored path to an absolute file path, or null when it escapes
        /// the uploads directory.
        /// </summary>
        private string? ResolveContained(string? imagePath)
        {
            var fileName = PromotionImagePaths.FileNameOf(imagePath);

            if (fileName == null)
            {
                if (!string.IsNullOrWhiteSpace(imagePath))
                    _logger.LogWarning(
                        "Refusing to touch {ImagePath}: resolves outside the uploads directory.",
                        imagePath);

                return null;
            }

            var uploadsRoot = UploadsRoot;
            var resolved = Path.GetFullPath(Path.Combine(uploadsRoot, fileName));

            // Belt and braces over FileNameOf: the final word is the resolved path.
            if (!resolved.StartsWith(uploadsRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                return null;

            return resolved;
        }
    }
}

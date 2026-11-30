using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Storefront.Api.Data;
using Storefront.Api.Models;
using Storefront.Api.Utility;

namespace Storefront.Api.Services
{
    public interface IMediaAssetService
    {
        /// <summary>
        /// Stores an uploaded image and returns its asset, reusing an existing row
        /// when the same bytes were uploaded before - and writing its file back
        /// when the row has outlived it.
        /// </summary>
        /// <returns><c>null</c> when the content is not a supported image.</returns>
        Task<MediaAsset?> StoreAsync(IFormFile image, int userId, CancellationToken ct = default);

        Task<List<MediaAsset>> ListAsync(int page, int pageSize, CancellationToken ct = default);

        Task<int> CountAsync(CancellationToken ct = default);
    }

    public class MediaAssetService : IMediaAssetService
    {
        private static readonly Dictionary<string, string> MimeByExtension = new()
        {
            [".jpg"] = "image/jpeg",
            [".png"] = "image/png",
            [".webp"] = "image/webp",
        };

        private readonly AppDbContext _context;
        private readonly IPromotionImageStorage _storage;
        private readonly ILogger<MediaAssetService> _logger;

        public MediaAssetService(
            AppDbContext context,
            IPromotionImageStorage storage,
            ILogger<MediaAssetService> logger)
        {
            _context = context;
            _storage = storage;
            _logger = logger;
        }

        public async Task<MediaAsset?> StoreAsync(
            IFormFile image, int userId, CancellationToken ct = default)
        {
            if (image.Length < ImageValidator.HeaderLength)
                return null;

            // Read once into memory: the same bytes are needed for the hash, the
            // format check and the write, and the upload size is already capped.
            using var buffer = new MemoryStream();
            await using (var source = image.OpenReadStream())
            {
                await source.CopyToAsync(buffer, ct);
            }

            var bytes = buffer.ToArray();

            var extension = ImageValidator.DetectExtension(bytes);
            if (extension == null)
                return null;

            var contentHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

            // Deduplicate: the same artwork reused across campaigns should not
            // accumulate copies on disk.
            var existing = await _context.MediaAssets
                .FirstOrDefaultAsync(a => a.ContentHash == contentHash, ct);

            if (existing != null)
            {
                // Checked on every reuse, not only when the row is flagged: nothing
                // sets the flag when an object is deleted from the bucket by hand,
                // and an upload is rare enough that one HEAD request costs nothing.
                if (!await _storage.ExistsAsync(existing.FilePath, ct))
                {
                    await RestoreFileAsync(existing, bytes, extension, ct);
                }
                else if (existing.IsMissing)
                {
                    existing.IsMissing = false;
                    await _context.SaveChangesAsync(ct);
                }

                _logger.LogDebug("Reusing media asset {AssetId} for an identical upload.", existing.Id);
                return existing;
            }

            var filePath = await _storage.WriteAsync(bytes, extension, ct);

            var asset = new MediaAsset
            {
                FilePath = filePath,
                ContentHash = contentHash,
                MimeType = MimeByExtension[extension],
                ByteSize = bytes.Length,
                OriginalFileName = Path.GetFileName(image.FileName),
                CreatedByUserId = userId,
                CreatedAt = DateTime.UtcNow,
                IsMissing = false,
            };

            _context.MediaAssets.Add(asset);

            try
            {
                await _context.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Two concurrent uploads of identical bytes: the unique index wins,
                // so drop the file just written and reuse the row that landed.
                // Not the request's token: a client that hung up mid-upload
                // must not leave the orphaned object behind.
                await _storage.DeleteAsync(filePath, CancellationToken.None);

                var winner = await _context.MediaAssets
                    .FirstOrDefaultAsync(a => a.ContentHash == contentHash, ct);

                if (winner != null)
                    return winner;

                throw;
            }

            return asset;
        }

        /// <summary>
        /// Writes an asset's file again from an identical upload, and moves every
        /// promotion that shares the asset onto the new copy.
        /// </summary>
        /// <remarks>
        /// The row outlived its file: an object deleted from the R2 bucket, a
        /// volume restored without its uploads. Reusing the row as it stood gave
        /// the new promotion the same dead link as the old ones.
        /// <para>
        /// A new key rather than the old one: Cloudflare may still hold the 404
        /// for the old URL, and the objects are served as immutable, so a URL is
        /// never expected to start answering differently.
        /// </para>
        /// <para>
        /// Promotions are repointed before the asset row. If the second write
        /// fails, the images already show, and the row still names the lost file,
        /// so the next identical upload repairs it again - the reverse order would
        /// leave a row that looks healthy and promotions that stay broken.
        /// </para>
        /// </remarks>
        private async Task RestoreFileAsync(
            MediaAsset asset, byte[] bytes, string extension, CancellationToken ct)
        {
            var lostPath = asset.FilePath;
            var filePath = await _storage.WriteAsync(bytes, extension, ct);

            var moved = await _context.ItemPromotions
                .Where(p => p.MediaAssetId == asset.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ImagePath, filePath), ct);

            asset.FilePath = filePath;
            asset.IsMissing = false;
            await _context.SaveChangesAsync(ct);

            _logger.LogWarning(
                "Media asset {AssetId} had lost its file {LostPath}; restored from an identical upload "
                + "as {FilePath}, and {Count} promotions moved to it.",
                asset.Id, lostPath, filePath, moved);
        }

        public Task<List<MediaAsset>> ListAsync(
            int page, int pageSize, CancellationToken ct = default) =>
            _context.MediaAssets
                .AsNoTracking()
                .OrderByDescending(a => a.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

        public Task<int> CountAsync(CancellationToken ct = default) =>
            _context.MediaAssets.CountAsync(ct);
    }
}

using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Storefront.Api.Data;
using Storefront.Api.DTOs;
using Storefront.Api.DTOs.ItemPromotion;
using Storefront.Api.Mapping;
using Storefront.Api.Models;
using Storefront.Api.Options;
using Storefront.Api.Utility;

namespace Storefront.Api.Services
{
    /// <summary>Outcome of a write, distinguishing rejection from not-found.</summary>
    public record PromotionResult(
        bool Succeeded,
        ItemPromotionResponseDto? Promotion = null,
        string? Error = null,
        bool NotFound = false)
    {
        public static PromotionResult Rejected(string error) => new(false, Error: error);

        public static PromotionResult Missing() => new(false, NotFound: true);
    }

    public interface IPromotionService
    {
        Task<PromotionResult> CreateAsync(
            ItemPromotionCreateRequestDto dto, int userId, string userName, CancellationToken ct = default);

        Task<PromotionResult> UpdateAsync(
            int id, ItemPromotionUpdateRequestDto dto, int userId, CancellationToken ct = default);

        /// <summary>Points one promotion at new artwork, leaving every other field alone.</summary>
        Task<PromotionResult> ReplaceImageAsync(
            int id, IFormFile image, int userId, string userName, CancellationToken ct = default);

        /// <summary>Retires a promotion, keeping the row and its image.</summary>
        Task<PromotionResult> ArchiveAsync(int id, int userId, CancellationToken ct = default);

        /// <summary>Clones an archived promotion into a new one, reusing its image.</summary>
        Task<PromotionResult> ReactivateAsync(
            int id, ReactivatePromotionRequestDto dto, int userId, string userName,
            CancellationToken ct = default);

        Task<ItemPromotionResponseDto?> GetByIdAsync(int id, CancellationToken ct = default);

        Task<PagedResultDto<ItemPromotionResponseDto>> GetByStatusAsync(
            string? status, int page, int pageSize, CancellationToken ct = default);

        Task<List<ItemPromotionResponseDto>> GetAllAsync(CancellationToken ct = default);

        Task<List<ItemPromotionResponseDto>> GetActiveAsync(CancellationToken ct = default);

        Task<List<ItemPromotionResponseDto>> GetCreatedAfterAsync(
            DateTime? minCreatedAt, CancellationToken ct = default);

        Task<PagedResultDto<ItemPromotionResponseDto>> GetActivePagedAsync(
            int page, int pageSize, string? timeZone, PromotionFilterDto? filter = null,
            CancellationToken ct = default);

        Task<List<PromotionStatusHistoryDto>?> GetHistoryAsync(int id, CancellationToken ct = default);

        Task<List<CategoryDto>> GetCategoriesAsync(CancellationToken ct = default);

        Task<int> CountMissingImagesAsync(CancellationToken ct = default);
    }

    public class PromotionService : IPromotionService
    {
        // Internal so the media audit can drop cached promotions whose
        // ImageMissing it has just changed.
        internal const string PromotionScope = "item-promotions";
        private const string CategoryScope = "categories";

        private string ArchivedIsReadOnly =>
            _localizer["Promoção arquivada não pode ser editada. Reative-a primeiro."];

        private string InvalidImageFormat =>
            _localizer["Formato de imagem inválido. Envie JPEG, PNG ou WebP."];

        private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

        private readonly AppDbContext _context;
        private readonly IVersionedCache _cache;
        private readonly IMediaAssetService _media;
        private readonly IAuditLogger _audit;
        private readonly ILogger<PromotionService> _logger;
        private readonly IStringLocalizer<SharedResource> _localizer;

        /// <summary>The storage's public origin, joined onto every image path.</summary>
        private readonly string _imageBaseUrl;

        private readonly Expression<Func<ItemPromotion, ItemPromotionResponseDto>> _toDto;

        public PromotionService(
            AppDbContext context,
            IVersionedCache cache,
            IMediaAssetService media,
            IAuditLogger audit,
            IOptions<StorageOptions> storage,
            ILogger<PromotionService> logger,
            IStringLocalizer<SharedResource> localizer)
        {
            _context = context;
            _cache = cache;
            _media = media;
            _audit = audit;
            _logger = logger;
            _localizer = localizer;

            _imageBaseUrl = storage.Value.PublicBaseUrl;
            _toDto = ItemPromotionMapping.ToResponseDto(_imageBaseUrl);
        }

        // ===============================
        // CREATE
        // ===============================
        public async Task<PromotionResult> CreateAsync(
            ItemPromotionCreateRequestDto dto, int userId, string userName, CancellationToken ct = default)
        {
            if (dto.Image == null || dto.Image.Length == 0)
                return PromotionResult.Rejected(_localizer["Imagem é obrigatória."]);

            var rejection = ValidateWindowAndPrices(dto.Price, dto.PriceBefore, dto.DateStart, dto.DateEnd);
            if (rejection != null)
                return PromotionResult.Rejected(rejection);

            if (!await _context.Categories.AnyAsync(c => c.Id == dto.CategoryId, ct))
                return PromotionResult.Rejected(_localizer["Categoria inválida."]);

            var asset = await _media.StoreAsync(dto.Image, userId, ct);
            if (asset == null)
                return PromotionResult.Rejected(InvalidImageFormat);

            var status = PromotionWindow.StatusAt(
                dto.Publish, dto.DateStart, dto.DateEnd, await ShopClock.NowAsync(_context, ct));

            var promotion = new ItemPromotion
            {
                Name = dto.Name,
                Price = dto.Price,
                PriceBefore = dto.PriceBefore,
                ImagePath = asset.FilePath,
                MediaAssetId = asset.Id,

                DateStart = Floating(dto.DateStart),
                DateEnd = Floating(dto.DateEnd),
                RequiresPrescription = dto.RequiresPrescription,

                Status = status,
                CategoryId = dto.CategoryId,
                ProductType = dto.ProductType,

                // Audit fields come from the authenticated caller, never the request.
                CreatedByUserId = userId,
                CreatedByUserName = userName,
                CreatedAt = DateTime.UtcNow,
            };

            _context.ItemPromotions.Add(promotion);
            await _context.SaveChangesAsync(ct);

            await RecordTransitionAsync(promotion, null, status, userId, "created", ct);
            await _audit.RecordAsync(userId, userName, "create", nameof(ItemPromotion), promotion.Id, null, ct);
            await InvalidateCacheAsync();

            return new PromotionResult(true, promotion.ToDto(_imageBaseUrl));
        }

        // ===============================
        // UPDATE
        // ===============================
        public async Task<PromotionResult> UpdateAsync(
            int id, ItemPromotionUpdateRequestDto dto, int userId, CancellationToken ct = default)
        {
            var promotion = await _context.ItemPromotions.FindAsync([id], ct);

            if (promotion == null)
                return PromotionResult.Missing();

            if (promotion.Status == PromotionStatus.Archived)
                return PromotionResult.Rejected(ArchivedIsReadOnly);

            var rejection = ValidateWindowAndPrices(dto.Price, dto.PriceBefore, dto.DateStart, dto.DateEnd);
            if (rejection != null)
                return PromotionResult.Rejected(rejection);

            if (!await _context.Categories.AnyAsync(c => c.Id == dto.CategoryId, ct))
                return PromotionResult.Rejected(_localizer["Categoria inválida."]);

            var previousStatus = promotion.Status;

            promotion.Name = dto.Name;
            promotion.Price = dto.Price;
            promotion.PriceBefore = dto.PriceBefore;
            promotion.DateStart = Floating(dto.DateStart);
            promotion.DateEnd = Floating(dto.DateEnd);
            promotion.CategoryId = dto.CategoryId;
            promotion.ProductType = dto.ProductType;
            promotion.RequiresPrescription = dto.RequiresPrescription;
            promotion.Status = PromotionWindow.StatusAt(
                dto.Publish, dto.DateStart, dto.DateEnd, await ShopClock.NowAsync(_context, ct));
            promotion.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync(ct);

            if (previousStatus != promotion.Status)
                await RecordTransitionAsync(promotion, previousStatus, promotion.Status, userId, "edited", ct);

            await _audit.RecordAsync(userId, null, "update", nameof(ItemPromotion), id, null, ct);
            await InvalidateCacheAsync();

            return new PromotionResult(true, promotion.ToDto(_imageBaseUrl));
        }

        // ===============================
        // REPLACE IMAGE
        // ===============================

        /// <remarks>
        /// Only this promotion moves to the new artwork. Others sharing the old
        /// asset - earlier runs of the same campaign, its duplicates - keep theirs,
        /// so each one's history still shows what it actually displayed. The old
        /// asset stays in the media library for the same reason.
        /// <para>
        /// The upload goes through <see cref="IMediaAssetService.StoreAsync"/>, so
        /// sending the same bytes as an asset whose file was lost restores that
        /// file for every promotion that shares it, this one included.
        /// </para>
        /// </remarks>
        public async Task<PromotionResult> ReplaceImageAsync(
            int id, IFormFile image, int userId, string userName, CancellationToken ct = default)
        {
            var promotion = await _context.ItemPromotions.FindAsync([id], ct);

            if (promotion == null)
                return PromotionResult.Missing();

            if (promotion.Status == PromotionStatus.Archived)
                return PromotionResult.Rejected(ArchivedIsReadOnly);

            var asset = await _media.StoreAsync(image, userId, ct);
            if (asset == null)
                return PromotionResult.Rejected(InvalidImageFormat);

            var previousAssetId = promotion.MediaAssetId;

            promotion.MediaAssetId = asset.Id;
            promotion.ImagePath = asset.FilePath;
            promotion.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync(ct);

            await _audit.RecordAsync(
                userId, userName, "replace-image", nameof(ItemPromotion), id,
                $"{{\"mediaAssetId\":{{\"from\":{previousAssetId?.ToString(CultureInfo.InvariantCulture) ?? "null"},\"to\":{asset.Id}}}}}",
                ct);
            await InvalidateCacheAsync();

            return new PromotionResult(true, promotion.ToDto(_imageBaseUrl));
        }

        // ===============================
        // ARCHIVE
        // ===============================
        public async Task<PromotionResult> ArchiveAsync(
            int id, int userId, CancellationToken ct = default)
        {
            var promotion = await _context.ItemPromotions.FindAsync([id], ct);

            if (promotion == null)
                return PromotionResult.Missing();

            if (promotion.Status == PromotionStatus.Archived)
                return PromotionResult.Rejected(_localizer["Promoção já está arquivada."]);

            var previousStatus = promotion.Status;

            // Deliberately does not touch the image file. Deleting it was what made
            // every retired promotion a total loss, with no way to run it again.
            promotion.Status = PromotionStatus.Archived;
            promotion.ArchivedAt = DateTime.UtcNow;
            promotion.ArchivedByUserId = userId;

            await _context.SaveChangesAsync(ct);

            await RecordTransitionAsync(
                promotion, previousStatus, PromotionStatus.Archived, userId, "archived", ct);
            await _audit.RecordAsync(userId, null, "archive", nameof(ItemPromotion), id, null, ct);
            await InvalidateCacheAsync();

            return new PromotionResult(true, promotion.ToDto(_imageBaseUrl));
        }

        // ===============================
        // REACTIVATE
        // ===============================
        public async Task<PromotionResult> ReactivateAsync(
            int id, ReactivatePromotionRequestDto dto, int userId, string userName,
            CancellationToken ct = default)
        {
            var source = await _context.ItemPromotions
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == id, ct);

            if (source == null)
                return PromotionResult.Missing();

            var price = dto.Price ?? source.Price;
            var priceBefore = dto.PriceBefore ?? source.PriceBefore;

            var rejection = ValidateWindowAndPrices(price, priceBefore, dto.DateStart, dto.DateEnd);
            if (rejection != null)
                return PromotionResult.Rejected(rejection);

            var now = await ShopClock.NowAsync(_context, ct);

            // A new row rather than flipping the old one back: the previous run
            // keeps its own dates and history, so the two can be compared.
            var clone = new ItemPromotion
            {
                Name = dto.Name ?? source.Name,
                Price = price,
                PriceBefore = priceBefore,

                // Same asset — no re-upload, and no second copy on disk.
                ImagePath = source.ImagePath,
                MediaAssetId = source.MediaAssetId,

                DateStart = Floating(dto.DateStart),
                DateEnd = Floating(dto.DateEnd),

                Status = PromotionWindow.StatusAt(dto.Publish, dto.DateStart, dto.DateEnd, now),
                CategoryId = source.CategoryId,
                ProductType = source.ProductType,

                // Carried from the source like the category and the artwork: the
                // same product runs again, and whether it needs a prescription is a
                // fact about the medicine, not about this campaign.
                RequiresPrescription = source.RequiresPrescription,

                SourcePromotionId = source.Id,

                CreatedByUserId = userId,
                CreatedByUserName = userName,
                CreatedAt = DateTime.UtcNow,
            };

            _context.ItemPromotions.Add(clone);
            await _context.SaveChangesAsync(ct);

            await RecordTransitionAsync(
                clone, null, clone.Status, userId, $"reactivated from #{source.Id}", ct);
            await _audit.RecordAsync(
                userId, userName, "reactivate", nameof(ItemPromotion), clone.Id,
                $"{{\"sourcePromotionId\":{source.Id}}}", ct);
            await InvalidateCacheAsync();

            return new PromotionResult(true, clone.ToDto(_imageBaseUrl));
        }

        // ===============================
        // READ
        // ===============================
        public Task<ItemPromotionResponseDto?> GetByIdAsync(int id, CancellationToken ct = default) =>
            _cache.GetOrSetAsync(PromotionScope, $"id:{id}", CacheTtl, async () =>
                await _context.ItemPromotions
                    .AsNoTracking()
                    .Where(p => p.Id == id)
                    .Select(_toDto)
                    .FirstOrDefaultAsync(ct));

        public Task<List<ItemPromotionResponseDto>> GetAllAsync(CancellationToken ct = default) =>
            _cache.GetOrSetAsync(PromotionScope, "all:by-end-date", CacheTtl, async () =>
                await _context.ItemPromotions
                    .AsNoTracking()
                    .Where(p => p.Status != PromotionStatus.Archived)
                    .OrderBy(p => p.DateEnd)
                    .Select(_toDto)
                    .ToListAsync(ct));

        public Task<PagedResultDto<ItemPromotionResponseDto>> GetByStatusAsync(
            string? status, int page, int pageSize, CancellationToken ct = default)
        {
            (page, pageSize) = ClampPaging(page, pageSize);

            var key = $"by-status:{status ?? "any"}:page:{page}:size:{pageSize}";

            return _cache.GetOrSetAsync(PromotionScope, key, CacheTtl, async () =>
            {
                var query = _context.ItemPromotions.AsNoTracking();

                if (!string.IsNullOrWhiteSpace(status))
                    query = query.Where(p => p.Status == status);

                var totalItems = await query.CountAsync(ct);

                var items = await query
                    .OrderByDescending(p => p.CreatedAt)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(_toDto)
                    .ToListAsync(ct);

                return Page(items, page, pageSize, totalItems);
            });
        }

        public Task<List<ItemPromotionResponseDto>> GetActiveAsync(CancellationToken ct = default) =>
            _cache.GetOrSetAsync(PromotionScope, "active:all", CacheTtl, async () =>
            {
                // No visitor's zone on this route: the shop's own clock.
                var now = await ShopClock.NowAsync(_context, ct);

                return await VisibleAt(now)
                    .OrderBy(p => p.DateEnd)
                    .Select(_toDto)
                    .ToListAsync(ct);
            });

        public Task<List<ItemPromotionResponseDto>> GetCreatedAfterAsync(
            DateTime? minCreatedAt, CancellationToken ct = default) =>
            _cache.GetOrSetAsync(
                PromotionScope, $"created-after:{minCreatedAt:yyyyMMddHHmm}", CacheTtl, async () =>
                {
                    var query = _context.ItemPromotions.AsNoTracking();

                    if (minCreatedAt.HasValue)
                        query = query.Where(p => p.CreatedAt >= minCreatedAt.Value);

                    return await query
                        .OrderByDescending(p => p.CreatedAt)
                        .Select(_toDto)
                        .ToListAsync(ct);
                });

        public Task<PagedResultDto<ItemPromotionResponseDto>> GetActivePagedAsync(
            int page, int pageSize, string? timeZone, PromotionFilterDto? filter = null,
            CancellationToken ct = default)
        {
            (page, pageSize) = ClampPaging(page, pageSize);

            var userTimeZone = Utilities.GetTimeZone(timeZone, _logger);
            var normalised = (filter ?? new PromotionFilterDto()).Normalised();

            // The window depends on the caller's time zone, and the result on every
            // filter, so all of them belong in the key — otherwise the first
            // caller's result is served to everyone.
            var key = $"active:tz:{userTimeZone.Id}:page:{page}:size:{pageSize}:{normalised.CacheKey()}";

            return _cache.GetOrSetAsync(PromotionScope, key, CacheTtl, async () =>
            {
                var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, userTimeZone);

                var query = ApplyFilter(VisibleAt(nowLocal), normalised);

                var totalItems = await query.CountAsync(ct);

                var items = await Sort(query, normalised.Sort)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(_toDto)
                    .ToListAsync(ct);

                return Page(items, page, pageSize, totalItems);
            });
        }

        /// <summary>
        /// Narrows a storefront query by search term, category and price range.
        /// </summary>
        /// <remarks>
        /// <c>Contains</c> translates to a <c>LIKE '%term%'</c>, which cannot use the
        /// name index. That is the right trade at this size — a shop's whole catalogue
        /// is hundreds of rows, and a MySQL full-text index would add a schema
        /// dependency for a scan that costs nothing yet. Worth revisiting if a
        /// catalogue reaches tens of thousands of rows.
        /// <para>
        /// The search ignores letter case by saying so, rather than by trusting
        /// the database to: MySQL's collation already did, but EF Core InMemory -
        /// the Portfolio profile's database - compares ordinally, and there
        /// "vitamin" found nothing while "Vitamin" found two offers. On MySQL the
        /// LOWER() changes nothing the LIKE could use; its collation still ignores
        /// accents too.
        /// </para>
        /// </remarks>
        private static IQueryable<ItemPromotion> ApplyFilter(
            IQueryable<ItemPromotion> query, PromotionFilterDto filter)
        {
            if (!string.IsNullOrEmpty(filter.Search))
            {
                var term = filter.Search.ToLowerInvariant();
                query = query.Where(p => p.Name.ToLower().Contains(term));
            }

            if (filter.CategoryId is int categoryId)
                query = query.Where(p => p.CategoryId == categoryId);

            if (filter.MinPrice is decimal min)
                query = query.Where(p => p.Price >= min);

            if (filter.MaxPrice is decimal max)
                query = query.Where(p => p.Price <= max);

            return query;
        }

        private static IQueryable<ItemPromotion> Sort(
            IQueryable<ItemPromotion> query, string? sort) => sort switch
            {
                PromotionSort.PriceAscending => query.OrderBy(p => p.Price).ThenBy(p => p.Id),
                PromotionSort.PriceDescending => query.OrderByDescending(p => p.Price).ThenBy(p => p.Id),
                PromotionSort.Newest => query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id),
                PromotionSort.Name => query.OrderBy(p => p.Name).ThenBy(p => p.Id),

                // Default: whatever expires soonest, so the grid leads with the
                // promotions a visitor has least time left to act on.
                _ => query.OrderBy(p => p.DateEnd).ThenBy(p => p.Id),
            };

        public async Task<List<PromotionStatusHistoryDto>?> GetHistoryAsync(
            int id, CancellationToken ct = default)
        {
            if (!await _context.ItemPromotions.AnyAsync(p => p.Id == id, ct))
                return null;

            return await _context.PromotionStatusHistory
                .AsNoTracking()
                .Where(h => h.PromotionId == id)
                .OrderBy(h => h.ChangedAt)
                .Select(h => new PromotionStatusHistoryDto
                {
                    FromStatus = h.FromStatus,
                    ToStatus = h.ToStatus,
                    ChangedByUserId = h.ChangedByUserId,
                    Reason = h.Reason,
                    ChangedAt = h.ChangedAt,
                })
                .ToListAsync(ct);
        }

        public Task<List<CategoryDto>> GetCategoriesAsync(CancellationToken ct = default) =>
            _cache.GetOrSetAsync(CategoryScope, "all", CacheTtl, async () =>
                await _context.Categories
                    .AsNoTracking()
                    .OrderBy(c => c.Name)
                    .Select(c => new CategoryDto { Id = c.Id, Name = c.Name })
                    .ToListAsync(ct));

        /// <summary>
        /// How many promotions point at an image file that is gone — the residue of
        /// uploads having had no volume before Phase 0.
        /// </summary>
        public Task<int> CountMissingImagesAsync(CancellationToken ct = default) =>
            _context.ItemPromotions
                .CountAsync(p => p.MediaAsset == null || p.MediaAsset.IsMissing, ct);

        // ===============================
        // HELPERS
        // ===============================

        private IQueryable<ItemPromotion> VisibleAt(DateTime now) =>
            _context.ItemPromotions
                .AsNoTracking()
                .Where(PromotionWindow.VisibleAt(now));

        private string? ValidateWindowAndPrices(
            decimal price, decimal? priceBefore, DateTime dateStart, DateTime dateEnd)
        {
            // Only meaningful when an original price was supplied: without one
            // there is nothing to be a discount from, and the item is sold at
            // Price alone.
            if (priceBefore.HasValue && price >= priceBefore.Value)
                return _localizer["Preço promocional deve ser menor que o preço original."];

            if (dateStart > dateEnd)
                return _localizer["Data inicial deve ser menor ou igual à data final."];

            return null;
        }

        /// <summary>
        /// A window bound as it is stored: floating wall-clock time, no zone.
        /// </summary>
        /// <remarks>
        /// The ticks are kept - "2026-12-01T00:00:00Z" is stored as midnight of
        /// 1 December, as it always was - and only the kind is dropped. A value
        /// bound with a "Z" otherwise left this request's response saying
        /// "2026-12-01T00:00:00Z" while every later read says
        /// "2026-12-01T00:00:00", and a browser in Brazil prints the first as
        /// 30 November. See <see cref="ItemPromotion.DateStart"/>.
        /// </remarks>
        private static DateTime Floating(DateTime value) =>
            DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

        private static (int Page, int PageSize) ClampPaging(int page, int pageSize) =>
            (page <= 0 ? 1 : page, pageSize is <= 0 or > 50 ? 12 : pageSize);

        private static PagedResultDto<T> Page<T>(List<T> items, int page, int pageSize, int totalItems) =>
            new()
            {
                Items = items,
                Page = page,
                PageSize = pageSize,
                TotalItems = totalItems,
                HasMore = page * pageSize < totalItems,
            };

        private async Task RecordTransitionAsync(
            ItemPromotion promotion, string? from, string to, int? userId, string reason,
            CancellationToken ct)
        {
            _context.PromotionStatusHistory.Add(new PromotionStatusHistory
            {
                PromotionId = promotion.Id,
                FromStatus = from,
                ToStatus = to,
                ChangedByUserId = userId,
                Reason = reason,
                ChangedAt = DateTime.UtcNow,
            });

            await _context.SaveChangesAsync(ct);
        }

        /// <summary>
        /// Drops this process's cached promotion reads after a write.
        /// </summary>
        /// <remarks>
        /// It also used to broadcast "PromotionsChanged" over SignalR so open
        /// storefronts reloaded. That channel is gone (ADR 0009): every open tab
        /// held a WebSocket straight to the origin. Cloudflare's copy of the public
        /// reads is not touched here; it expires within the minute on its own.
        /// </remarks>
        private Task InvalidateCacheAsync() => _cache.InvalidateScopeAsync(PromotionScope);
    }
}

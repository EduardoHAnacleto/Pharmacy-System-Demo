using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Storefront.Api.DTOs;
using Storefront.Api.DTOs.ItemPromotion;
using Storefront.Api.Infrastructure;
using Storefront.Api.Mapping;
using Storefront.Api.Models;
using Storefront.Api.Options;
using Storefront.Api.Services;

namespace Storefront.Api.Controllers
{
    /// <summary>
    /// Promotion endpoints. Reads are public — this is a storefront; writes require
    /// an Admin token.
    /// </summary>
    [ApiController]
    [Route("api/v1/item-promotions")]
    public class ItemPromotionController : ControllerBase
    {
        private readonly IPromotionService _promotions;
        private readonly IMediaAssetService _media;
        private readonly string _imageBaseUrl;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public ItemPromotionController(
            IPromotionService promotions,
            IMediaAssetService media,
            IOptions<StorageOptions> storage,
            IStringLocalizer<SharedResource> localizer)
        {
            _promotions = promotions;
            _media = media;
            _imageBaseUrl = storage.Value.PublicBaseUrl;
            _localizer = localizer;
        }

        // ===============================
        // CURRENT USER
        // ===============================
        private int CurrentUserId => User.UserId();

        private string CurrentUserName => User.UserName();

        // ===============================
        // CREATE
        // ===============================
        [HttpPost]
        [Authorize(Roles = Roles.Admin)]
        [Consumes("multipart/form-data")]
        [ImageUploadLimit]
        public async Task<IActionResult> Create(
            [FromForm] ItemPromotionCreateRequestDto dto, CancellationToken ct)
        {
            var result = await _promotions.CreateAsync(dto, CurrentUserId, CurrentUserName, ct);

            return result.Succeeded
                ? CreatedAtAction(nameof(GetById), new { id = result.Promotion!.Id }, result.Promotion)
                : Resolve(result);
        }

        // ===============================
        // UPDATE
        // ===============================
        [HttpPut("{id:int}")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> Update(
            int id, [FromBody] ItemPromotionUpdateRequestDto dto, CancellationToken ct)
        {
            var result = await _promotions.UpdateAsync(id, dto, CurrentUserId, ct);

            return result.Succeeded ? Ok(result.Promotion) : Resolve(result);
        }

        // ===============================
        // REPLACE IMAGE
        // ===============================

        /// <summary>
        /// Replaces the artwork of one promotion and nothing else.
        /// </summary>
        /// <remarks>
        /// Its own resource rather than a field of the update: the fields travel as
        /// JSON, an image as multipart, and an edit that changes only the price
        /// should not re-upload a file. Other promotions sharing the old asset
        /// keep it - see <see cref="IPromotionService.ReplaceImageAsync"/>.
        /// </remarks>
        [HttpPut("{id:int}/image")]
        [Authorize(Roles = Roles.Admin)]
        [Consumes("multipart/form-data")]
        [ImageUploadLimit]
        public async Task<IActionResult> ReplaceImage(
            int id, [FromForm] PromotionImageRequestDto dto, CancellationToken ct)
        {
            var result = await _promotions.ReplaceImageAsync(id, dto.Image, CurrentUserId, CurrentUserName, ct);

            return result.Succeeded ? Ok(result.Promotion) : Resolve(result);
        }

        // ===============================
        // ARCHIVE
        // ===============================

        /// <summary>
        /// Retires a promotion without destroying it. Replaces the old DELETE, which
        /// removed the row and its image file, making every finished campaign
        /// unrecoverable and unrepeatable.
        /// </summary>
        [HttpPatch("{id:int}/archive")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> Archive(int id, CancellationToken ct)
        {
            var result = await _promotions.ArchiveAsync(id, CurrentUserId, ct);

            return result.Succeeded ? Ok(result.Promotion) : Resolve(result);
        }

        // ===============================
        // REACTIVATE
        // ===============================

        /// <summary>
        /// Runs an archived promotion again under a new window, reusing its image
        /// and recording which promotion it came from.
        /// </summary>
        /// <remarks>
        /// <c>duplicate</c> is the same operation under the name an operator reaches
        /// for when copying a live promotion: both clone the row under a new window
        /// and keep the lineage. One implementation, two routes, rather than two
        /// implementations that drift.
        /// </remarks>
        [HttpPost("{id:int}/reactivate")]
        [HttpPost("{id:int}/duplicate")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> Reactivate(
            int id, [FromBody] ReactivatePromotionRequestDto dto, CancellationToken ct)
        {
            var result = await _promotions.ReactivateAsync(id, dto, CurrentUserId, CurrentUserName, ct);

            return result.Succeeded
                ? CreatedAtAction(nameof(GetById), new { id = result.Promotion!.Id }, result.Promotion)
                : Resolve(result);
        }

        // ===============================
        // GET BY ID
        // ===============================
        [HttpGet("{id:int}")]
        [EdgeCacheable]
        public async Task<IActionResult> GetById(int id, CancellationToken ct)
        {
            var promotion = await _promotions.GetByIdAsync(id, ct);

            return promotion == null ? NotFound() : Ok(promotion);
        }

        // ===============================
        // HISTORY
        // ===============================
        [HttpGet("{id:int}/history")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> GetHistory(int id, CancellationToken ct)
        {
            var history = await _promotions.GetHistoryAsync(id, ct);

            return history == null ? NotFound() : Ok(history);
        }

        // ===============================
        // LIST BY STATUS
        // ===============================

        /// <summary>
        /// Admin listing. Pass <c>status=Archived</c> for the library of past
        /// promotions available to reactivate.
        /// </summary>
        [HttpGet]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> GetByStatus(
            CancellationToken ct,
            [FromQuery] string? status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 12)
        {
            if (status != null && !PromotionStatus.IsValid(status))
                return BadRequest(_localizer["Status inválido."].Value);

            return Ok(await _promotions.GetByStatusAsync(status, page, pageSize, ct));
        }

        // ===============================
        // ADMIN SUMMARY
        // ===============================
        [HttpGet("missing-images/count")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> CountMissingImages(CancellationToken ct) =>
            Ok(new { count = await _promotions.CountMissingImagesAsync(ct) });

        // ===============================
        // MEDIA LIBRARY
        // ===============================
        [HttpGet("media-assets")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> GetMediaAssets(
            CancellationToken ct,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 24)
        {
            if (page <= 0) page = 1;
            if (pageSize is <= 0 or > 100) pageSize = 24;

            var assets = await _media.ListAsync(page, pageSize, ct);
            var totalItems = await _media.CountAsync(ct);

            return Ok(new PagedResultDto<MediaAssetDto>
            {
                Items = assets.ConvertAll(ToMediaAssetDto),
                Page = page,
                PageSize = pageSize,
                TotalItems = totalItems,
                HasMore = page * pageSize < totalItems,
            });
        }

        /// <summary>
        /// Adds an image to the library without attaching it to anything, and
        /// answers with the URL browsers fetch it from.
        /// </summary>
        /// <remarks>
        /// For artwork that belongs to no promotion: the hero picture, which the
        /// settings screen then saves as an address like any other field. The
        /// library sits under item-promotions because it began as their artwork,
        /// but nothing in it is theirs alone - the same format check, the same
        /// deduplication, the same bucket, and the same audit that flags a lost
        /// file.
        /// <para>
        /// 200 rather than 201: identical bytes uploaded before answer with the
        /// asset that already holds them, so nothing new may have been created.
        /// </para>
        /// </remarks>
        [HttpPost("media-assets")]
        [Authorize(Roles = Roles.Admin)]
        [Consumes("multipart/form-data")]
        [ImageUploadLimit]
        public async Task<IActionResult> UploadMediaAsset(
            [FromForm] PromotionImageRequestDto dto, CancellationToken ct)
        {
            var asset = await _media.StoreAsync(dto.Image, CurrentUserId, ct);

            return asset == null
                ? BadRequest(_localizer["Formato de imagem inválido. Envie JPEG, PNG ou WebP."].Value)
                : Ok(ToMediaAssetDto(asset));
        }

        private MediaAssetDto ToMediaAssetDto(MediaAsset asset) => new()
        {
            Id = asset.Id,
            Url = PublicImageUrl.Build(_imageBaseUrl, asset.FilePath),
            MimeType = asset.MimeType,
            ByteSize = asset.ByteSize,
            IsMissing = asset.IsMissing,
            CreatedAt = asset.CreatedAt,
        };

        // ===============================
        // STOREFRONT READS
        // ===============================
        /// <summary>
        /// Every promotion not archived, drafts and scheduled ones included: the
        /// admin's offers table.
        /// </summary>
        /// <remarks>
        /// Not <see cref="EdgeCacheableAttribute"/>, unlike the storefront's reads
        /// around it. Its one reader is the screen that changes these promotions,
        /// and a copy kept for 15 s by the browser (45 s by the edge) put an offer
        /// archived a moment before back in the table, still active.
        /// </remarks>
        [HttpGet("all")]
        public async Task<IActionResult> GetAll(CancellationToken ct) =>
            Ok(await _promotions.GetAllAsync(ct));

        [HttpGet("active/all")]
        [EdgeCacheable]
        public async Task<IActionResult> GetActive(CancellationToken ct) =>
            Ok(await _promotions.GetActiveAsync(ct));

        [HttpGet("created-after")]
        [EdgeCacheable]
        public async Task<IActionResult> GetAllCreatedAfter(
            [FromQuery] DateTime? minCreatedAt, CancellationToken ct) =>
            Ok(await _promotions.GetCreatedAfterAsync(minCreatedAt, ct));

        /// <summary>
        /// The storefront grid: publishable promotions inside their date window.
        /// </summary>
        /// <remarks>
        /// Search, category and price filters are bound from the query string, so an
        /// unfiltered request behaves exactly as before.
        /// </remarks>
        [HttpGet("active")]
        [EdgeCacheable]
        public async Task<IActionResult> GetActivePaged(
            CancellationToken ct,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 12,
            [FromQuery] string? timeZone = null,
            [FromQuery] PromotionFilterDto? filter = null) =>
            Ok(await _promotions.GetActivePagedAsync(page, pageSize, timeZone, filter, ct));

        [HttpGet("categories/all")]
        [EdgeCacheable]
        public async Task<IActionResult> GetAllCategories(CancellationToken ct) =>
            Ok(await _promotions.GetCategoriesAsync(ct));

        // ===============================
        // RESULT MAPPING
        // ===============================
        private IActionResult Resolve(PromotionResult result) =>
            result.NotFound ? NotFound() : BadRequest(result.Error);
    }
}

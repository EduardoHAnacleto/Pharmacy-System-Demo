using Microsoft.EntityFrameworkCore;
using Storefront.Api.Data;
using Storefront.Api.Utility;

namespace Storefront.Api.Services
{
    /// <summary>
    /// The shop's wall-clock time: what a promotion's window is read against when
    /// no visitor is asking.
    /// </summary>
    /// <remarks>
    /// The storefront reads the window on the visitor's clock. The status a write
    /// derives, the hourly sweep and the admin's alerts used UTC instead, so in
    /// Brazil a promotion turned Active three hours before the storefront showed
    /// it, and Expired three hours before it left. Reading the shop's own zone
    /// makes them agree wherever the shop is. One small query per call: writes,
    /// the sweep and the alerts are all rare enough not to need a cache.
    /// </remarks>
    internal static class ShopClock
    {
        public static async Task<DateTime> NowAsync(AppDbContext context, CancellationToken ct = default)
        {
            // Ordered, though there is one row: an unordered First is what EF Core
            // warns about in the log on every start, and the warning was this.
            var zone = await context.StoreSettings
                .AsNoTracking()
                .OrderBy(s => s.Id)
                .Select(s => s.TimeZone)
                .FirstOrDefaultAsync(ct);

            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Utilities.GetTimeZone(zone));
        }
    }
}

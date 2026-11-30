using System.Linq.Expressions;

namespace Storefront.Api.Models
{
    /// <summary>
    /// When a promotion is on: the one rule, for the storefront query, the status a
    /// write derives, the hourly sweep and the admin's alerts.
    /// </summary>
    /// <remarks>
    /// From <see cref="ItemPromotion.DateStart"/>, to the minute, and through the
    /// whole of <see cref="ItemPromotion.DateEnd"/>'s day. The admin picks the end
    /// as a calendar date and the form stores its midnight; read as an instant,
    /// that midnight closed the promotion as its last day began, so the day the
    /// shopkeeper chose never went live - a promotion created with today as its
    /// end was born Expired.
    /// <para>
    /// <c>now</c> is wall-clock time where the window is read, because the dates are
    /// floating (see <see cref="ItemPromotion.DateStart"/>): the visitor's clock on
    /// the storefront, the shop's (<see cref="StoreSettings.TimeZone"/>) everywhere
    /// nobody is visiting.
    /// </para>
    /// </remarks>
    public static class PromotionWindow
    {
        /// <summary>Whether the window has opened by <paramref name="now"/>.</summary>
        public static bool HasStarted(DateTime start, DateTime now) => start <= now;

        /// <summary>Whether the whole of the end's day is behind <paramref name="now"/>.</summary>
        public static bool HasEnded(DateTime end, DateTime now) => end < now.Date;

        /// <summary>The status a published or unpublished promotion has at <paramref name="now"/>.</summary>
        public static string StatusAt(bool publish, DateTime start, DateTime end, DateTime now)
        {
            if (!publish)
                return PromotionStatus.Draft;

            if (HasEnded(end, now))
                return PromotionStatus.Expired;

            return HasStarted(start, now) ? PromotionStatus.Active : PromotionStatus.Scheduled;
        }

        /// <summary>
        /// The storefront's filter, as an expression the database runs.
        /// </summary>
        /// <remarks>
        /// <c>DateEnd &gt;= today</c> is <see cref="HasEnded"/> turned around, written
        /// as a plain comparison with a parameter so it translates to SQL and can
        /// use the (status, date_start, date_end) index.
        /// </remarks>
        public static Expression<Func<ItemPromotion, bool>> VisibleAt(DateTime now)
        {
            var today = now.Date;

            return p => PromotionStatus.Publishable.Contains(p.Status)
                        && p.DateStart <= now
                        && p.DateEnd >= today;
        }
    }
}

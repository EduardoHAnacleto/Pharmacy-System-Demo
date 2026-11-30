namespace Storefront.Api.Options
{
    /// <summary>
    /// How long the public reads may be reused, by the browser and by Cloudflare.
    /// </summary>
    /// <remarks>
    /// The sum is the worst-case delay before a promotion an admin just saved
    /// shows up for a visitor who opens the shop: at most a minute, by decision
    /// (ADR 0009). Nothing purges Cloudflare on a write, so the edge share is
    /// what bounds staleness. Within that minute each edge location sends the
    /// origin at most one request per distinct URL.
    /// </remarks>
    public class EdgeCacheOptions
    {
        public const string SectionName = "EdgeCache";

        /// <summary>Browser reuse (<c>max-age</c>). Short, because no one can purge it.</summary>
        public int BrowserSeconds { get; set; } = 15;

        /// <summary>Cloudflare reuse (<c>s-maxage</c>), on top of the browser's.</summary>
        public int EdgeSeconds { get; set; } = 45;
    }

    /// <summary>
    /// Where the real client address comes from when the API sits behind a proxy.
    /// </summary>
    public class ProxyOptions
    {
        public const string SectionName = "Proxy";

        /// <summary>
        /// Request header carrying the visitor's IP - <c>CF-Connecting-IP</c>
        /// behind Cloudflare. Empty means the TCP peer is the client.
        /// </summary>
        /// <remarks>
        /// Only set this where nothing but the proxy can reach the API: anyone
        /// who can connect directly can write the header and pick their own
        /// address. On the EC2 host the API publishes no port at all - the only
        /// way in is the Cloudflare Tunnel - which is what makes it safe there.
        /// </remarks>
        public string ClientIpHeader { get; set; } = string.Empty;
    }
}

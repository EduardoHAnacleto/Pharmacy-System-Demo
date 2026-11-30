using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Storefront.Api.Options;

namespace Storefront.Api.Infrastructure
{
    /// <summary>
    /// Marks a public, anonymous read as reusable by browsers and by Cloudflare.
    /// </summary>
    /// <remarks>
    /// Sets <c>Cache-Control: public, max-age, s-maxage</c> from
    /// <see cref="EdgeCacheOptions"/> on 2xx responses only - a 404 or a 500 keeps
    /// the API-wide <c>no-store</c>, so an outage is never cached.
    /// <para>
    /// It also answers CORS for every caller with <c>Access-Control-Allow-Origin: *</c>,
    /// whether or not the request carried an Origin. Cloudflare ignores
    /// <c>Vary: Origin</c>, and ASP.NET's CORS middleware only writes the header
    /// when an Origin is present: so the first request to a URL - a crawler, a
    /// health check, curl - would be cached without it, and every browser served
    /// that copy would be refused the response. A wildcard is safe here because
    /// these endpoints are anonymous, carry no cookies and return the same bytes
    /// to everyone; it is also why the storefront sends them uncredentialed.
    /// </para>
    /// </remarks>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    public sealed class EdgeCacheableAttribute : ResultFilterAttribute, IEnableCorsAttribute
    {
        /// <summary>Any origin, no credentials, reads only. Registered in Program.cs.</summary>
        public const string CorsPolicyName = "PublicRead";

        /// <summary>
        /// Selects <see cref="CorsPolicyName"/> for the endpoint, so ASP.NET's own
        /// CORS middleware answers with the wildcard too.
        /// </summary>
        /// <remarks>
        /// Setting the header in this filter alone was not enough: the middleware
        /// applies its headers in a Response.OnStarting callback, after the
        /// filter, and under the default policy it overwrote the wildcard with
        /// the caller's origin and added Allow-Credentials. One attribute doing
        /// both jobs also means a cacheable endpoint cannot be given the wrong
        /// CORS policy by forgetting a second attribute.
        /// </remarks>
        public string? PolicyName { get; set; } = CorsPolicyName;

        public override void OnResultExecuting(ResultExecutingContext context)
        {
            var status = context.Result is IStatusCodeActionResult { StatusCode: int code }
                ? code
                : context.HttpContext.Response.StatusCode;

            if (status is < 200 or >= 300)
                return;

            var options = context.HttpContext.RequestServices
                .GetRequiredService<IOptions<EdgeCacheOptions>>().Value;

            var headers = context.HttpContext.Response.Headers;

            headers.CacheControl =
                $"public, max-age={options.BrowserSeconds}, s-maxage={options.EdgeSeconds}";

            headers.AccessControlAllowOrigin = "*";
            headers.Remove(HeaderNames.AccessControlAllowCredentials);

            // Varying on Origin is meaningless with a wildcard, and Cloudflare
            // would not honour it anyway.
            var vary = headers.Vary.ToString()
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(v => !v.Equals(HeaderNames.Origin, StringComparison.OrdinalIgnoreCase))
                .ToArray();

            if (vary.Length == 0)
                headers.Remove(HeaderNames.Vary);
            else
                headers.Vary = string.Join(", ", vary);
        }
    }

    public static class EdgeCachingExtensions
    {
        /// <summary>
        /// Makes every /api response <c>no-store</c> unless an endpoint says otherwise.
        /// </summary>
        /// <remarks>
        /// Opt in, never out. With Cloudflare in front, a response without
        /// cache headers is at the mercy of whatever cache rule matches it; one
        /// that marks a whole path eligible would happily cache an admin listing.
        /// Only <see cref="EdgeCacheableAttribute"/> lifts this.
        /// </remarks>
        public static IApplicationBuilder UseApiNoStoreByDefault(this IApplicationBuilder app) =>
            app.Use(async (context, next) =>
            {
                if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.OnStarting(() =>
                    {
                        if (!context.Response.Headers.ContainsKey(HeaderNames.CacheControl))
                            context.Response.Headers.CacheControl = "no-store";

                        return Task.CompletedTask;
                    });
                }

                await next(context);
            });

        /// <summary>
        /// Takes the client address from <see cref="ProxyOptions.ClientIpHeader"/>.
        /// </summary>
        /// <remarks>
        /// Behind the Cloudflare Tunnel every request reaches the API from the
        /// cloudflared container, so each per-IP rate limit - five logins per
        /// five minutes among them - would become one global limit: a single
        /// script guessing passwords would lock every admin out.
        /// </remarks>
        public static IApplicationBuilder UseClientIpFromHeader(
            this IApplicationBuilder app, string headerName)
        {
            if (string.IsNullOrWhiteSpace(headerName))
                return app;

            return app.Use(async (context, next) =>
            {
                if (context.Request.Headers.TryGetValue(headerName, out var values))
                {
                    // X-Forwarded-For style lists put the client first.
                    var first = values.ToString().Split(',')[0].Trim();

                    if (System.Net.IPAddress.TryParse(first, out var address))
                        context.Connection.RemoteIpAddress = address;
                }

                await next(context);
            });
        }
    }
}

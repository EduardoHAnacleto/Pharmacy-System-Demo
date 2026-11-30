using System.Security.Claims;

namespace Storefront.Api.Infrastructure
{
    /// <summary>
    /// Who an authenticated request is, as the audit columns record it.
    /// </summary>
    /// <remarks>
    /// Three controllers carried their own copy of these two lines. In one place,
    /// a token that lacks a claim is handled the same way everywhere and has a
    /// test that says so: every endpoint that calls these is <c>[Authorize]</c>,
    /// so no request through the pipeline can reach the fallbacks.
    /// </remarks>
    public static class ClaimsPrincipalExtensions
    {
        /// <summary>The user id from the token's subject, or 0 when it has none that parses.</summary>
        public static int UserId(this ClaimsPrincipal user) =>
            int.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;

        /// <summary>The username from the token, or <c>"unknown"</c> when it carries none.</summary>
        public static string UserName(this ClaimsPrincipal user) => user.Identity?.Name ?? "unknown";
    }
}

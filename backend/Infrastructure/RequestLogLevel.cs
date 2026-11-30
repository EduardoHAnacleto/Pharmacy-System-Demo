using Serilog.Events;

namespace Storefront.Api.Infrastructure
{
    /// <summary>
    /// The level each request is logged at, by Serilog's request logging.
    /// </summary>
    /// <remarks>
    /// Serilog's own default, plus one rule: a successful health check is
    /// Verbose, under any level this API is configured to write, so the probes
    /// Docker and the tunnel send every few seconds stay out of the log until one
    /// of them fails.
    /// <para>
    /// A 499 - the client hung up, which a phone on a train does all day - is
    /// Information, like any other request: it says something about the
    /// visitor's connection, nothing about this server.
    /// </para>
    /// </remarks>
    public static class RequestLogLevel
    {
        public static LogEventLevel For(HttpContext context, double elapsedMs, Exception? error)
        {
            if (error != null || context.Response.StatusCode >= StatusCodes.Status500InternalServerError)
                return LogEventLevel.Error;

            if (context.Request.Path.StartsWithSegments("/health"))
                return LogEventLevel.Verbose;

            return LogEventLevel.Information;
        }
    }
}

using System.Globalization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Storefront.Api.Localization;

namespace Storefront.Api.Infrastructure
{
    /// <summary>
    /// Turns any unhandled exception into a ProblemDetails response.
    /// </summary>
    /// <remarks>
    /// Every controller action used to be unguarded, so a failed file write or a
    /// concurrency conflict surfaced as a bare 500 — with a full stack trace
    /// attached, because the deployment also ran in the Development environment.
    /// The detail text here never includes exception messages: the log gets those,
    /// the client gets a trace id to quote.
    /// </remarks>
    public class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<GlobalExceptionHandler> _logger;
        private readonly EnabledLanguages _languages;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public GlobalExceptionHandler(
            ILogger<GlobalExceptionHandler> logger,
            EnabledLanguages languages,
            IStringLocalizer<SharedResource> localizer)
        {
            _logger = logger;
            _languages = languages;
            _localizer = localizer;
        }

        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            // A cancelled request is the client hanging up, not a server fault.
            if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
            {
                return false;
            }

            var traceId = httpContext.TraceIdentifier;

            _logger.LogError(
                exception,
                "Unhandled exception on {Method} {Path} (traceId {TraceId}).",
                httpContext.Request.Method,
                httpContext.Request.Path,
                traceId);

            // The request's language, read here again: this handler runs outside
            // UseRequestLanguage, and the UI culture set in there did not survive
            // the exception's trip back out through its await.
            CultureInfo.CurrentUICulture =
                _languages.ForAcceptLanguage(httpContext.Request.GetTypedHeaders().AcceptLanguage);

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = _localizer["Erro interno"],
                Detail = _localizer["Ocorreu um erro inesperado. Tente novamente."],
                Instance = $"{httpContext.Request.Method} {httpContext.Request.Path}",
            };

            problem.Extensions["traceId"] = traceId;

            httpContext.Response.StatusCode = problem.Status.Value;
            await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);

            return true;
        }
    }
}

using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Storefront.Api.Infrastructure
{
    /// <summary>
    /// Lets one endpoint read a JSON body sent as <c>text/plain</c>.
    /// </summary>
    /// <remarks>
    /// For the analytics beacon. With the storefront on Cloudflare Pages and the
    /// API on its own host, every request is cross-origin, and
    /// <c>Content-Type: application/json</c> makes a request "non-simple":
    /// <list type="bullet">
    /// <item>The browser sends an OPTIONS preflight first - one more request
    /// reaching the origin for every batch of events.</item>
    /// <item><c>navigator.sendBeacon</c>, which flushes the queue as the page
    /// closes, refuses a cross-origin JSON body outright - and that is when the
    /// most interesting event, the WhatsApp handoff, tends to fire.</item>
    /// </list>
    /// <c>text/plain</c> is a CORS-safelisted type, so neither happens.
    /// <para>
    /// Opt-in per endpoint rather than global: accepting text/plain everywhere
    /// would let any page on the web post a "simple", unpreflighted request to
    /// every JSON endpoint.
    /// </para>
    /// </remarks>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class AcceptsTextPlainJsonAttribute : Attribute;

    public sealed class TextPlainJsonInputFormatter : TextInputFormatter
    {
        public TextPlainJsonInputFormatter()
        {
            SupportedMediaTypes.Add(MediaTypeHeaderValue.Parse("text/plain"));
            SupportedEncodings.Add(Encoding.UTF8);
        }

        public override bool CanRead(InputFormatterContext context) =>
            base.CanRead(context)
            && context.HttpContext.GetEndpoint()?.Metadata
                .GetMetadata<AcceptsTextPlainJsonAttribute>() != null;

        public override async Task<InputFormatterResult> ReadRequestBodyAsync(
            InputFormatterContext context, Encoding encoding)
        {
            var http = context.HttpContext;

            // MVC's own serializer settings, so this body binds exactly as the
            // same JSON sent as application/json would.
            var json = http.RequestServices
                .GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;

            try
            {
                var model = await JsonSerializer.DeserializeAsync(
                    http.Request.Body, context.ModelType, json, http.RequestAborted);

                return await InputFormatterResult.SuccessAsync(model);
            }
            catch (JsonException)
            {
                var localizer = http.RequestServices.GetRequiredService<IStringLocalizer<SharedResource>>();
                context.ModelState.TryAddModelError(context.ModelName, localizer["O corpo da requisição não é um JSON válido."]);

                return await InputFormatterResult.FailureAsync();
            }
        }
    }
}

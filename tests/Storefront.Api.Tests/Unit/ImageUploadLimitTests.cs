using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Storefront.Api.Infrastructure;
using Storefront.Api.Options;
using Xunit;

namespace Storefront.Api.Tests.Unit;

/// <summary>
/// The upload limit's paths an HTTP test cannot reach: the test server always
/// sends a Content-Length and offers no request-size feature, and the endpoints
/// only ever receive multipart.
/// </summary>
public class ImageUploadLimitTests
{
    private static (ResourceExecutingContext Context, DefaultHttpContext Http) Request(
        Stream body, string contentType, long? length)
    {
        var services = new ServiceCollection()
            .AddSingleton(Microsoft.Extensions.Options.Options.Create(new UploadOptions()))
            .AddLogging()
            .AddLocalization(options => options.ResourcesPath = "Resources")
            .BuildServiceProvider();

        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Body = body;
        http.Request.ContentType = contentType;
        http.Request.ContentLength = length;

        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());

        return (new ResourceExecutingContext(action, [], []), http);
    }

    /// <summary>
    /// Runs the filter in a language, as UseRequestLanguage would have set it
    /// from the request's Accept-Language.
    /// </summary>
    private static async Task<bool> RunAsync(ResourceExecutingContext context, string language = "pt-BR")
    {
        var reached = false;
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

        try
        {
            await new ImageUploadLimitAttribute().OnResourceExecutionAsync(context, () =>
            {
                reached = true;
                return Task.FromResult<ResourceExecutedContext>(null!);
            });
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        return reached;
    }

    [Fact]
    public async Task AChunkedUploadThatRunsPastTheLimit_GetsThe413WithTheLimit()
    {
        // No Content-Length to judge by: the server is told where to stop, and
        // stopping surfaces as a 413 while the form is read.
        var bodySize = new BodySizeFeature();
        var (context, http) = Request(
            new FailingStream(new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge)),
            "multipart/form-data; boundary=b",
            length: null);
        http.Features.Set<IHttpMaxRequestBodySizeFeature>(bodySize);

        Assert.False(await RunAsync(context));

        Assert.Equal(new UploadOptions().MaxRequestBytes, bodySize.MaxRequestBodySize);
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, result.StatusCode);
        Assert.Equal("O envio passa do limite de 5 MB por imagem.", result.Value);
    }

    [Fact]
    public async Task AFormThatCannotBeRead_IsStillA400_NotA500()
    {
        // Model binding answered these with a 400 when it read the form itself.
        var (context, _) = Request(
            new MemoryStream("not a multipart body"u8.ToArray()), "multipart/form-data; boundary=b", length: 20);

        Assert.False(await RunAsync(context));

        var result = Assert.IsType<BadRequestObjectResult>(context.Result);
        Assert.Equal("O formulário enviado não pôde ser lido.", result.Value);
    }

    [Fact]
    public async Task TheRefusal_IsInTheRequestsLanguage_NumbersIncluded()
    {
        // 5.1 rather than 5,1: the number is written the way the sentence's own
        // language writes it.
        var (overLimit, _) = Request(
            new FailingStream(new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge)),
            "multipart/form-data; boundary=b",
            length: null);
        var (unreadable, _) = Request(
            new MemoryStream("not a multipart body"u8.ToArray()), "multipart/form-data; boundary=b", length: 20);

        await RunAsync(overLimit, "en-NZ");
        await RunAsync(unreadable, "en-NZ");

        Assert.Equal(
            "The upload is over the 5 MB limit per image.",
            Assert.IsType<ObjectResult>(overLimit.Result).Value);
        Assert.Equal(
            "The form sent could not be read.",
            Assert.IsType<BadRequestObjectResult>(unreadable.Result).Value);
    }

    [Fact]
    public async Task ABodyThatIsNotAForm_IsLeftToTheAction()
    {
        var (context, _) = Request(new MemoryStream("{}"u8.ToArray()), "application/json", length: 2);

        Assert.True(await RunAsync(context));
        Assert.Null(context.Result);
    }

    private sealed class BodySizeFeature : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly => false;

        public long? MaxRequestBodySize { get; set; }
    }

    /// <summary>A request body that fails the way Kestrel's does when it hits its limit.</summary>
    private sealed class FailingStream(Exception failure) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => throw failure;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
            ValueTask.FromException<int>(failure);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
            Task.FromException<int>(failure);

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

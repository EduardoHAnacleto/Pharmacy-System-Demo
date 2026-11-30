using Microsoft.AspNetCore.Http;
using Serilog.Events;
using Storefront.Api.Infrastructure;
using Xunit;

namespace Storefront.Api.Tests.Unit;

/// <summary>
/// What each request costs in the log. The rules exist because of what the
/// containers' logs showed: health probes as most of the lines, and a visitor
/// hanging up recorded as a server error.
/// </summary>
public class RequestLogLevelTests
{
    private static HttpContext Request(string path, int status)
    {
        var http = new DefaultHttpContext();
        http.Request.Path = path;
        http.Response.StatusCode = status;
        return http;
    }

    [Fact]
    public void AHealthyProbe_StaysOutOfTheLog_AndAFailingOneDoesNot()
    {
        Assert.Equal(LogEventLevel.Verbose, RequestLogLevel.For(Request("/health/ready", 200), 1, null));
        Assert.Equal(LogEventLevel.Error, RequestLogLevel.For(Request("/health/ready", 503), 1, null));
    }

    [Theory]
    [InlineData(200)]
    [InlineData(404)]
    // The client hung up: about its connection, not this server.
    [InlineData(StatusCodes.Status499ClientClosedRequest)]
    public void AnOrdinaryRequest_IsInformation(int status) =>
        Assert.Equal(LogEventLevel.Information, RequestLogLevel.For(Request("/api/v1/store-settings", status), 1, null));

    [Fact]
    public void AServerFailure_IsAnError_WithOrWithoutTheException()
    {
        Assert.Equal(LogEventLevel.Error, RequestLogLevel.For(Request("/api/v1/orders", 500), 1, null));
        Assert.Equal(
            LogEventLevel.Error,
            RequestLogLevel.For(Request("/api/v1/orders", 200), 1, new InvalidOperationException()));
    }
}

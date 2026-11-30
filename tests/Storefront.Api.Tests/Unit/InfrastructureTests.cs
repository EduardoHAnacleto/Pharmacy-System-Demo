using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Storefront.Api.Data;
using Storefront.Api.Infrastructure;
using Storefront.Api.Localization;
using Storefront.Api.Options;
using Storefront.Api.Services;
using Xunit;

namespace Storefront.Api.Tests.Unit;

public class GlobalExceptionHandlerTests
{
    private static GlobalExceptionHandler Handler() => new(
        NullLogger<GlobalExceptionHandler>.Instance,
        EnabledLanguages.FromSetting(null),
        new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance)));

    private static async Task<string> FailAsync(string? acceptLanguage = null)
    {
        var context = new DefaultHttpContext { TraceIdentifier = "trace-123" };
        context.Request.Method = "POST";
        context.Request.Path = "/api/v1/orders";
        if (acceptLanguage != null)
            context.Request.Headers.AcceptLanguage = acceptLanguage;
        context.Response.Body = new MemoryStream();

        var previous = CultureInfo.CurrentUICulture;
        try
        {
            Assert.True(await Handler().TryHandleAsync(
                context, new InvalidOperationException("connection string leaked here"), CancellationToken.None));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        Assert.Equal(500, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        return await new StreamReader(context.Response.Body).ReadToEndAsync();
    }

    [Fact]
    public async Task AnUnhandledError_BecomesAProblemWithATraceId_AndNoInternals()
    {
        // The log gets the exception; the client gets something to quote.
        var body = await FailAsync();

        Assert.Contains("trace-123", body);
        Assert.DoesNotContain("connection string", body);
    }

    [Fact]
    public async Task TheProblem_IsWorded_InTheLanguageTheRequestAsksFor()
    {
        // This handler runs outside UseRequestLanguage, so it reads the header itself.
        Assert.Contains("Erro interno", await FailAsync());
        Assert.Contains("Internal error", await FailAsync("en-NZ,en;q=0.9"));
    }

    [Fact]
    public async Task AClientThatHungUp_IsNotAServerFault()
    {
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();

        var context = new DefaultHttpContext { RequestAborted = aborted.Token };

        var handled = await Handler().TryHandleAsync(context, new OperationCanceledException(), CancellationToken.None);

        Assert.False(handled);
    }
}

public class AppDbContextFactoryTests
{
    private const string Variable = "ConnectionStrings__DefaultConnection";

    [Fact]
    public void TheEfTooling_GetsAContextWithoutTheApplicationsSecrets()
    {
        // `dotnet ef` would otherwise build the host, which refuses to start
        // with no connection string or signing key - exactly a CI runner's state.
        var previous = Environment.GetEnvironmentVariable(Variable);

        try
        {
            Environment.SetEnvironmentVariable(Variable, null);
            using var placeholder = new AppDbContextFactory().CreateDbContext([]);
            Assert.Contains("database=pharmacy_db", placeholder.Database.GetConnectionString(), StringComparison.OrdinalIgnoreCase);

            Environment.SetEnvironmentVariable(Variable, "server=db;port=3306;database=from_env;user=u;password=p");
            using var configured = new AppDbContextFactory().CreateDbContext([]);
            Assert.Contains("database=from_env", configured.Database.GetConnectionString(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, previous);
        }
    }
}

public class AuditLoggerTests
{
    [Fact]
    public async Task AFailedAuditWrite_NeverFailsTheActionItRecords()
    {
        // The admin's save has already happened; losing the audit line is
        // logged, not turned into an error for something that succeeded.
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql("server=127.0.0.1;port=1;database=x;user=x;password=x", ServerVersion.Parse("8.0"))
            .Options;

        var context = new AppDbContext(options);
        await context.DisposeAsync();

        var logger = new AuditLogger(context, NullLogger<AuditLogger>.Instance);

        await logger.RecordAsync(1, "admin", "update", "ItemPromotion", 7);
    }
}

public sealed class LocalPromotionImageStorageTests : IDisposable
{
    private sealed class Environment : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = string.Empty;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "tests";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Production";
    }

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"storefront-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private LocalPromotionImageStorage Storage(bool withWebRoot = true) => new(
        new Environment
        {
            WebRootPath = withWebRoot ? Path.Combine(_root, "wwwroot") : null!,
            ContentRootPath = _root,
        },
        NullLogger<LocalPromotionImageStorage>.Instance);

    [Theory]
    [InlineData(true)]
    // The host resolved no web root: fall back to ./wwwroot under the content root.
    [InlineData(false)]
    public async Task AFile_RoundTripsThroughTheUploadsFolder(bool withWebRoot)
    {
        var storage = Storage(withWebRoot);

        var stored = await storage.WriteAsync([1, 2, 3], ".png");

        Assert.StartsWith("/images/promotions/", stored, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_root, "wwwroot", "images", "promotions", stored.Split('/').Last())));
        Assert.True(await storage.ExistsAsync(stored));
        Assert.Equal(new byte[] { 1, 2, 3 }, await storage.ReadAsync(stored));

        await storage.DeleteAsync(stored);

        Assert.False(await storage.ExistsAsync(stored));
        Assert.Null(await storage.ReadAsync(stored));
    }

    [Theory]
    [InlineData("/images/promotions/../../appsettings.json")]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    [InlineData(null)]
    public async Task APathOutsideTheUploadsFolder_IsNeverTouched(string? path)
    {
        var outside = Path.Combine(_root, "appsettings.json");
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(outside, "{}");

        var storage = Storage();

        Assert.False(await storage.ExistsAsync(path));
        Assert.Null(await storage.ReadAsync(path));
        await storage.DeleteAsync(path);

        Assert.True(File.Exists(outside));
    }
}

public class EdgeCacheableAttributeTests
{
    private static ResultExecutingContext Context(int status, string? vary) =>
        Context(new ObjectResult(null) { StatusCode = status }, StatusCodes.Status200OK, vary);

    private static ResultExecutingContext Context(IActionResult result, int responseStatus, string? vary = null)
    {
        var services = new ServiceCollection()
            .AddSingleton(Microsoft.Extensions.Options.Options.Create(new EdgeCacheOptions()))
            .BuildServiceProvider();

        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.StatusCode = responseStatus;
        if (vary != null)
            http.Response.Headers.Vary = vary;

        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());

        return new ResultExecutingContext(action, [], result, controller: new object());
    }

    [Fact]
    public void AValueReturnedWithoutOk_IsJudgedByTheResponseStatus()
    {
        // Every marked endpoint returns through Ok(...) today. ActionResult<T>
        // turns `return list;` into an ObjectResult with no status of its own,
        // and the next endpoint written that way must still be cached.
        var context = Context(new ObjectResult(new[] { 1, 2 }), StatusCodes.Status200OK);

        new EdgeCacheableAttribute().OnResultExecuting(context);

        Assert.Equal("public, max-age=15, s-maxage=45", context.HttpContext.Response.Headers.CacheControl.ToString());
        Assert.Equal("*", context.HttpContext.Response.Headers.AccessControlAllowOrigin.ToString());
    }

    [Fact]
    public void AResultWithNoStatus_OnAFailedResponse_IsNotCached()
    {
        var context = Context(new EmptyResult(), StatusCodes.Status404NotFound);

        new EdgeCacheableAttribute().OnResultExecuting(context);

        Assert.False(context.HttpContext.Response.Headers.ContainsKey("Cache-Control"));
        Assert.False(context.HttpContext.Response.Headers.ContainsKey("Access-Control-Allow-Origin"));
    }

    [Fact]
    public void OtherVaryTokens_SurviveTheOriginOneBeingDropped()
    {
        var context = Context(200, "Origin, Accept-Encoding");

        new EdgeCacheableAttribute().OnResultExecuting(context);

        Assert.Equal("Accept-Encoding", context.HttpContext.Response.Headers.Vary.ToString());
        Assert.Equal("public, max-age=15, s-maxage=45", context.HttpContext.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public void AnError_KeepsItsHeadersUntouched()
    {
        var context = Context(503, "Origin");

        new EdgeCacheableAttribute().OnResultExecuting(context);

        Assert.Equal("Origin", context.HttpContext.Response.Headers.Vary.ToString());
        Assert.False(context.HttpContext.Response.Headers.ContainsKey("Cache-Control"));
    }
}

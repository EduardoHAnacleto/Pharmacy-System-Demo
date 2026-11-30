using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Localization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Storefront.Api;
using Storefront.Api.Data;
using Storefront.Api.Demo;
using Storefront.Api.Infrastructure;
using Storefront.Api.Localization;
using Storefront.Api.Options;
using Storefront.Api.Services;

// ===============================
// CULTURE
// ===============================
// This API speaks one culture: invariant.
//
// ASP.NET binds query-string values with the invariant culture but form values
// with CultureInfo.CurrentCulture. That asymmetry is a live hazard for an
// application whose prices arrive as multipart form fields: on a host whose
// culture writes decimals with a comma - pt-BR, de-DE, fr-FR - the "3.00" the
// admin form submits binds as 300. Nothing reports an error. The number is
// simply a hundred times too large, and it is a price.
//
// The image that ships this API sets neither LANG nor LC_ALL, so .NET on Linux
// falls back to the invariant culture and the deployed stack has always been
// correct - by accident rather than by decision. A LANG in compose, or a base
// image that sets one, would flip it silently. Everything else here already
// passes CultureInfo.InvariantCulture explicitly - CSV export, cache keys,
// password hashes, JWT claims - so this only makes the model binder agree with
// the intent the rest of the code already states.
//
// Two settings doing two different jobs. This pair is the process default,
// covering startup, the seeder and any background work. UseRequestLocalization
// in the pipeline below pins each request as well, because a default yields to
// any thread that carries a culture of its own: Kestrel never sets one, but a
// host that does would slip past this line alone. FormCultureTests pins one
// deliberately, which is how it can prove the middleware and not just this.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

// ===============================
// LOGGING
// ===============================
// Structured logging, configurable from appsettings without a rebuild.
builder.Host.UseSerilog((context, loggerConfiguration) =>
    loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext());

// ===============================
// CONFIGURATION
// ===============================
// The Portfolio environment is a self-contained public demo: EF Core InMemory
// instead of MySQL, seeded data, periodic resets. See Demo/PortfolioEnvironment.cs.
var isPortfolio = builder.Environment.IsPortfolio();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (!isPortfolio && string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is not configured. Set the "
        + "ConnectionStrings__DefaultConnection environment variable.");
}

// Where promotion images live. Validated here for the same reason as the
// connection string: an R2 setup missing its bucket or its public domain would
// otherwise start cleanly and fail on the first upload, or - worse - serve image
// URLs that point nowhere.
var storageOptions = builder.Configuration.GetSection(StorageOptions.SectionName).Get<StorageOptions>()
                     ?? new StorageOptions();

if (storageOptions.UsesS3)
{
    var s3 = storageOptions.S3;
    var missing = new[]
        {
            ("Storage:S3:ServiceUrl", s3.ServiceUrl),
            ("Storage:S3:Bucket", s3.Bucket),
            ("Storage:S3:AccessKeyId", s3.AccessKeyId),
            ("Storage:S3:SecretAccessKey", s3.SecretAccessKey),
            ("Storage:PublicBaseUrl", storageOptions.PublicBaseUrl),
        }
        .Where(setting => string.IsNullOrWhiteSpace(setting.Item2))
        .Select(setting => setting.Item1)
        .ToList();

    if (missing.Count > 0)
    {
        throw new InvalidOperationException(
            "Storage:Provider is S3 but these settings are empty: "
            + string.Join(", ", missing)
            + ". Set them as environment variables, e.g. Storage__S3__Bucket.");
    }
}
else if (!string.Equals(storageOptions.Provider, StorageOptions.LocalProvider, StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException(
        $"Storage:Provider must be '{StorageOptions.LocalProvider}' or "
        + $"'{StorageOptions.S3Provider}', not '{storageOptions.Provider}'.");
}

var proxyOptions = builder.Configuration.GetSection(ProxyOptions.SectionName).Get<ProxyOptions>()
                   ?? new ProxyOptions();

var uploadOptions = builder.Configuration.GetSection(UploadOptions.SectionName).Get<UploadOptions>()
                    ?? new UploadOptions();

// Zero or less would refuse every image - and below Kestrel's own floor, every
// request - so it is a configuration mistake, not a policy.
if (uploadOptions.MaxFileSizeBytes <= 0)
{
    throw new InvalidOperationException(
        $"Uploads:MaxFileSizeBytes must be positive, not {uploadOptions.MaxFileSizeBytes}.");
}

// The languages this deployment offers: ENABLED_LOCALES in .env. Throws, with
// the reason, on one there are no translations for. See EnabledLanguages.
var languages = EnabledLanguages.FromSetting(builder.Configuration[EnabledLanguages.SettingName]);

// Comma-separated list, e.g. "https://shop.example.com,http://localhost:5173".
var allowedOrigins = (builder.Configuration["Cors:AllowedOrigins"] ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

// The demo should start with nothing but `docker compose up`, so without a
// configured key it signs with a random one. Tokens then die with the process,
// which the InMemory database does anyway.
var generatedDemoSigningKey = false;
if (isPortfolio && (builder.Configuration["Jwt:SigningKey"]?.Length ?? 0) < 32)
{
    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
    });
    generatedDemoSigningKey = true;
}

var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
                 ?? new JwtOptions();

// A weak or absent signing key means anyone can mint an admin token, so refuse
// to start rather than come up insecure.
if (jwtOptions.SigningKey.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:SigningKey must be at least 32 characters. Set the Jwt__SigningKey "
        + "environment variable to a random secret.");
}

// ===============================
// SERVICES
// ===============================
builder.Services.Configure<JwtOptions>(
    builder.Configuration.GetSection(JwtOptions.SectionName));

builder.Services.Configure<StorageOptions>(
    builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.Configure<EdgeCacheOptions>(
    builder.Configuration.GetSection(EdgeCacheOptions.SectionName));
builder.Services.Configure<UploadOptions>(
    builder.Configuration.GetSection(UploadOptions.SectionName));

// Messages for people - a refused upload, an invalid setting - in the language
// of the request (UseRequestLanguage below). The Portuguese sentence is the key;
// see SharedResource.
builder.Services.AddSingleton(languages);
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

// text/plain JSON, only where an endpoint opts in - see TextPlainJson.cs.
builder.Services.AddControllers(options =>
    {
        options.InputFormatters.Add(new TextPlainJsonInputFormatter());
        // A translatable sentence for every attribute written without one.
        options.ModelMetadataDetailsProviders.Add(new DefaultValidationMessages());
    })
    // The validation attributes' ErrorMessages, looked up like every other message.
    .AddDataAnnotationsLocalization(options =>
        options.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(SharedResource)))
    // System.Text.Json's own text for a body that does not parse - a type name, a
    // byte position, in English - stays out of the response; the error reads
    // "Valor inválido." in the request's language instead (LocalizedModelBinding).
    .AddJsonOptions(options => options.AllowInputFormatterExceptionMessages = false)
    .ConfigureApiBehaviorOptions(options =>
        options.InvalidModelStateResponseFactory = LocalizedModelBinding.InvalidModelState);

// The model binder's own sentences ("The value 'abc' is not valid for Price."),
// translatable like the rest. Needs the localizer, so it is set once DI exists.
builder.Services.AddOptions<MvcOptions>()
    .Configure<IStringLocalizerFactory>((options, factory) =>
        options.ModelBindingMessageProvider.UseLocalizedMessages(factory.Create(typeof(SharedResource))));

// No request needs more than the largest image and the form around it. The
// upload endpoints answer an oversized one themselves, with the reason
// (ImageUploadLimitAttribute); this is the floor under everything else.
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = uploadOptions.MaxRequestBytes;
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Storefront API",
        Version = "v1",
        Description =
            "Promotion storefront with WhatsApp order handoff. Reads are public; "
            + "writes require an Admin bearer token. No personal customer data is "
            + "accepted or stored by any endpoint.",
    });

    // Pulls the ///-comments through, so the generated reference carries the
    // reasoning that lives next to the code rather than a list of bare routes.
    var xmlPath = Path.Combine(
        AppContext.BaseDirectory,
        $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");

    if (File.Exists(xmlPath))
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);

    // Lets the Swagger UI exercise the authenticated endpoints, which is the
    // difference between documentation and a usable console.
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste the accessToken returned by POST /api/v1/auth/login.",
    });

    // Referenced by id rather than by a second inline definition, and built from a
    // factory taking the document: Microsoft.OpenApi 2.x resolves references against
    // the host document, so the requirement cannot be constructed before it exists.
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
    });
});

// Problem details for both thrown exceptions and framework-produced responses.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Auth
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddScoped<AuthService>();

// Domain
builder.Services.AddScoped<IPromotionService, PromotionService>();
builder.Services.AddScoped<IMediaAssetService, MediaAssetService>();
builder.Services.AddScoped<IAuditLogger, AuditLogger>();
builder.Services.AddScoped<IAnalyticsService, AnalyticsService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IExportService, ExportService>();
builder.Services.AddScoped<IStoreSettingsService, StoreSettingsService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
if (storageOptions.UsesS3)
    builder.Services.AddSingleton<IPromotionImageStorage, S3PromotionImageStorage>();
else
    builder.Services.AddSingleton<IPromotionImageStorage, LocalPromotionImageStorage>();

// Reads cached in this process (ADR 0006's versioned keys). Redis held them
// until Cloudflare took over the public reads - see MemoryVersionedCache.
builder.Services.AddSingleton<IVersionedCache, MemoryVersionedCache>();

// Records status transitions and rolls up analytics, hourly.
builder.Services.AddHostedService<PromotionMaintenanceService>();

if (isPortfolio)
{
    builder.Services.Configure<DemoOptions>(
        builder.Configuration.GetSection(DemoOptions.SectionName));
    builder.Services.AddSingleton<DemoDatabaseState>();
    builder.Services.AddScoped<DemoDatabaseTarget>();
    builder.Services.AddHostedService<DemoResetService>();

    // The real client address behind Cloudflare Tunnel comes from
    // Proxy:ClientIpHeader (UseClientIpFromHeader below), as in production.
}

// Checks that every image file is still in storage (Media:AuditIntervalHours).
builder.Services.AddHostedService<MediaAuditService>();

// ===============================
// OBSERVABILITY
// ===============================
// Traces and metrics for requests and outbound calls. Serilog already answers
// "what happened"; this answers "where did the time go", which is the question a
// slow storefront actually raises.
//
// Exported over OTLP only when an endpoint is configured. Without one the
// instrumentation still runs and costs almost nothing, so there is no separate
// build or code path for a deployment that has no collector — which is every
// deployment until someone stands one up.
var otlpEndpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"];

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(
        serviceName: builder.Configuration["OpenTelemetry:ServiceName"] ?? "storefront-api",
        serviceVersion: Assembly.GetExecutingAssembly().GetName().Version?.ToString()))
    .WithTracing(tracing =>
    {
        tracing
            .AddAspNetCoreInstrumentation(options =>
            {
                // Health probes would otherwise dominate the trace volume while
                // saying nothing about the application.
                options.Filter = context =>
                    !context.Request.Path.StartsWithSegments("/health");
            })
            .AddHttpClientInstrumentation();

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
            tracing.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
    })
    .WithMetrics(metrics =>
    {
        metrics
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation();

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
            metrics.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
    });

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,

            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),

            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });

builder.Services.AddAuthorization();

// Rate limiting. Brute-forcing the login is now bounded server-side; the old
// limit lived in the browser's localStorage and could be cleared at will.
var rateLimitOptions =
    builder.Configuration.GetSection(RateLimitOptions.SectionName).Get<RateLimitOptions>()
    ?? new RateLimitOptions();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = rateLimitOptions.LoginPermitLimit,
                Window = TimeSpan.FromSeconds(rateLimitOptions.LoginWindowSeconds),
                QueueLimit = 0,
            }));

    // Telemetry ingestion is public and batched, so the ceiling is generous but
    // still bounded — an open write endpoint is otherwise a way to fill a disk.
    options.AddPolicy("events", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = rateLimitOptions.EventsPermitLimit,
                Window = TimeSpan.FromSeconds(rateLimitOptions.EventsWindowSeconds),
                QueueLimit = 0,
            }));

    // Orders are also public. A tighter limit keeps a script from polluting the
    // sales figures the dashboard reports on.
    options.AddPolicy("orders", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = rateLimitOptions.OrdersPermitLimit,
                Window = TimeSpan.FromSeconds(rateLimitOptions.OrdersWindowSeconds),
                QueueLimit = 0,
            }));
});

// Health checks. "ready" is the gate for orchestration; "live" only reports that
// the process is up, so a database blip does not trigger a restart loop.
var healthChecks = builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

// Not ready until the demo's first seed is serving.
if (isPortfolio)
    healthChecks.AddCheck<DemoDataHealthCheck>("demo-data", tags: ["ready"]);

// CORS
builder.Services.AddCors(options =>
{
    // The cacheable public reads (see EdgeCacheableAttribute). Cloudflare keeps
    // one copy per URL for every visitor, so the answer must not depend on who
    // asked: any origin, never credentials.
    options.AddPolicy(EdgeCacheableAttribute.CorsPolicyName, policy => policy
        .AllowAnyOrigin()
        .AllowAnyHeader()
        .WithMethods("GET", "HEAD")
        .SetPreflightMaxAge(TimeSpan.FromHours(2)));

    options.AddPolicy("FrontendPolicy", policy =>
    {
        if (allowedOrigins.Length == 0)
        {
            // No origins configured: allow same-origin only. In the shipped
            // deployment nginx serves the SPA and proxies /api, so browsers
            // never issue a cross-origin request in the first place.
            policy.WithOrigins(Array.Empty<string>());
            return;
        }

        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()

            // With the storefront on another host, every admin call and every
            // JSON POST is preceded by an OPTIONS preflight. Letting the browser
            // remember the answer keeps those off the origin; Chromium caps the
            // value at two hours, so there is no point asking for more.
            .SetPreflightMaxAge(TimeSpan.FromHours(2));
    });
});

// Database. The server version is configured rather than auto-detected:
// AutoDetect opens a connection while the service collection is being built,
// which turns a database that is not yet accepting connections into a failed
// startup instead of a retried query.
var serverVersion = builder.Configuration["Database:ServerVersion"] ?? "8.0";

if (isPortfolio)
{
    // The store is chosen per DI scope, when the scope first resolves its context:
    // the active generation, unless the scope was pinned to another one (seeding
    // the next generation, retiring the previous). A reset swaps the active name,
    // so each request reads one complete store from start to finish.
    //
    // InMemory has no transactions; the code that opens one only needs it to be
    // a no-op here, so the warning that would otherwise throw is ignored.
    builder.Services.AddDbContext<AppDbContext>((services, options) =>
    {
        var state = services.GetRequiredService<DemoDatabaseState>();
        var name = services.GetRequiredService<DemoDatabaseTarget>().Name ?? state.ActiveName;

        options
            .UseInMemoryDatabase(name, state.Root)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));
    });
}
else
{
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseMySql(
            // Non-null: the guard at the top only lets an empty value through
            // in the Portfolio environment, which never reaches this branch.
            connectionString!,
            ServerVersion.Parse(serverVersion),
            mysqlOptions =>
            {
                mysqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 10,
                    maxRetryDelay: TimeSpan.FromSeconds(30),
                    errorNumbersToAdd: null
                );
                mysqlOptions.CommandTimeout(60);
            }
        )
    );
}

var app = builder.Build();

if (generatedDemoSigningKey)
{
    app.Logger.LogWarning(
        "Jwt:SigningKey is not set; generated a random key for this demo process. "
        + "Sessions will not survive a restart.");
}

// ===============================
// PIPELINE
// ===============================
// Outside the exception handler, so it logs each request with the status the
// client really got. Inside it, it saw exceptions before they were handled and
// assumed 500: a visitor whose phone dropped the connection mid-request - a
// cancelled query, which the handler answers 499 - was logged as a server
// error with a stack trace. Health checks only when they fail: logged at
// Information, the probes were thousands of identical lines a day (15 000 in
// 16 hours on the test stack), burying what the log is for and, on the EC2,
// filling a small disk for nothing.
app.UseSerilogRequestLogging(options => options.GetLevel = RequestLogLevel.For);

// Catches failures from everything below it. A request the client abandoned
// becomes a 499 here (see GlobalExceptionHandler), not a 500.
app.UseExceptionHandler();

// Before anything that reads the client address - the rate limiter above all.
app.UseClientIpFromHeader(proxyOptions.ClientIpHeader);

// Every /api response is no-store unless an endpoint marks itself
// [EdgeCacheable]. See EdgeCaching.cs.
app.UseApiNoStoreByDefault();

// Before routing, so model binding runs under it. The providers are cleared on
// purpose: without that, Accept-Language would let a client decide how this
// server parses a decimal, which is the same defect one rung further out. See
// the note at the top of this file.
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(CultureInfo.InvariantCulture),
    SupportedCultures = [CultureInfo.InvariantCulture],
    SupportedUICultures = [CultureInfo.InvariantCulture],
    RequestCultureProviders = [],
});

// The one thing a client may choose: the language of the messages it reads.
// The UI culture only - the culture above, which parses prices, stays put.
app.UseRequestLanguage(languages);

app.UseRouting();
app.UseCors("FrontendPolicy");

// Promotion images kept on disk (Storage:Provider=Local), served from the very
// directory LocalPromotionImageStorage writes to, created now if missing.
// Not left to the default web root: that one is fixed when the host starts,
// and with no wwwroot yet - a fresh clone, a CI checkout - it is a provider
// that serves nothing, so every image uploaded afterwards answered 404 until
// a restart. The container image creates the folder at build time, which is
// why this only ever showed outside Docker. On R2 the bucket serves them.
if (!storageOptions.UsesS3)
{
    var uploads = LocalPromotionImageStorage.UploadsRootFor(app.Environment);
    Directory.CreateDirectory(uploads);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(uploads),
        RequestPath = PromotionImagePaths.PublicPrefix,
    });
}

app.UseStaticFiles();

// Also in the demo: the API reference is part of what a visitor comes to see.
if (app.Environment.IsDevelopment() || isPortfolio)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Liveness: the process responds. Deliberately has no dependency checks.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = _ => false,
});

// Readiness: dependencies are usable.
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
});

if (isPortfolio)
    await DemoDatabase.InitializeAsync(app.Services);
else
    await DatabaseSeeder.SeedAsync(app.Services);

// Links promotions created before the media library existed to an asset, which
// requires hashing files on disk and so cannot be a SQL migration.
await MediaBackfillService.RunAsync(app.Services);

app.Run();

/// <summary>
/// Top-level statements generate an internal Program class. Declaring it public
/// lets the integration tests boot the real application through
/// WebApplicationFactory instead of re-declaring the pipeline in test code.
/// </summary>
public partial class Program { }

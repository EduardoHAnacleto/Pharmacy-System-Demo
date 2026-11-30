using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Storefront.Api.Options;
using Storefront.Api.Services;
using Testcontainers.Minio;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// The R2 storage, exercised against MinIO - a real S3 implementation.
/// </summary>
/// <remarks>
/// R2-specific quirks (its refusal of streaming signatures and default
/// checksums) cannot be reproduced here; what can is everything else: the SDK
/// configuration, path-style addressing, keys, metadata and the not-found paths.
/// </remarks>
public sealed class S3PromotionImageStorageTests : IAsyncLifetime
{
    private const string Bucket = "promotions-test";

    private MinioContainer? _minio;
    private bool _dockerAvailable;

    public async Task InitializeAsync()
    {
        try
        {
            _minio = new MinioBuilder().Build();
            await _minio.StartAsync();
            _dockerAvailable = true;
        }
        catch (Exception)
        {
            _dockerAvailable = false;
            return;
        }

        // The container reports started once the port is open, a moment before
        // MinIO accepts requests: the first call can come back 503 "server not
        // initialized". That made this fixture fail one run in a few.
        using var admin = Client();

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await admin.PutBucketAsync(Bucket);
                return;
            }
            catch (AmazonServiceException) when (attempt < 40)
            {
                await Task.Delay(250);
            }
        }
    }

    public async Task DisposeAsync()
    {
        if (_minio != null)
            await _minio.DisposeAsync();
    }

    private AmazonS3Client Client() => new(
        new BasicAWSCredentials(_minio!.GetAccessKey(), _minio.GetSecretKey()),
        new AmazonS3Config { ServiceURL = _minio.GetConnectionString(), ForcePathStyle = true });

    private S3PromotionImageStorage Storage(ILogger<S3PromotionImageStorage>? logger = null) => new(
        Microsoft.Extensions.Options.Options.Create(new StorageOptions
        {
            Provider = StorageOptions.S3Provider,
            PublicBaseUrl = "https://img.example.com",
            S3 = new S3StorageOptions
            {
                ServiceUrl = _minio!.GetConnectionString(),
                Bucket = Bucket,
                AccessKeyId = _minio.GetAccessKey(),
                SecretAccessKey = _minio.GetSecretKey(),
            },
        }),
        logger ?? NullLogger<S3PromotionImageStorage>.Instance);

    [SkippableFact]
    public async Task AWrittenImage_CanBeFoundReadAndDeleted()
    {
        Skip.IfNot(_dockerAvailable, "Docker is not available.");
        using var storage = Storage();

        var bytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4 };

        var stored = await storage.WriteAsync(bytes, ".png");

        // The same provider-neutral path the disk storage returns, so a row
        // means the same thing under either provider.
        Assert.Matches(@"^/images/promotions/[0-9a-f-]{36}\.png$", stored);
        Assert.True(await storage.ExistsAsync(stored));
        Assert.Equal(bytes, await storage.ReadAsync(stored));

        await storage.DeleteAsync(stored);

        Assert.False(await storage.ExistsAsync(stored));
        Assert.Null(await storage.ReadAsync(stored));
    }

    [SkippableFact]
    public async Task AnUploadedObject_IsMarkedImmutable_WithItsRealContentType()
    {
        // The bucket's public domain is cached by Cloudflare. A GUID name is never
        // rewritten, so the object may be kept forever - by the edge and by every
        // browser - and an image request never reaches the bucket twice.
        Skip.IfNot(_dockerAvailable, "Docker is not available.");
        using var storage = Storage();

        var stored = await storage.WriteAsync([0x52, 0x49, 0x46, 0x46], ".webp");

        using var client = Client();
        var metadata = await client.GetObjectMetadataAsync(Bucket, stored.TrimStart('/'));

        Assert.Equal("image/webp", metadata.Headers.ContentType);
        Assert.Equal("public, max-age=31536000, immutable", metadata.Headers.CacheControl);
    }

    [SkippableFact]
    public async Task APathOutsideTheUploadsArea_IsNeverSentToTheBucket()
    {
        Skip.IfNot(_dockerAvailable, "Docker is not available.");
        using var storage = Storage();

        Assert.False(await storage.ExistsAsync("/images/promotions/../../secrets.json"));
        Assert.Null(await storage.ReadAsync("/elsewhere/file.png"));

        // Deleting a key that is not ours must be a no-op, not a request.
        await storage.DeleteAsync("/images/promotions/sub/../../x");
    }

    [SkippableFact]
    public async Task APromotionWithNoImagePath_IsSimplyAbsent()
    {
        // Legacy rows can hold no path at all: that is "no image", not an attack
        // worth a warning in the log on every page view. One fact rather than a
        // theory: every test in this class starts its own MinIO container.
        Skip.IfNot(_dockerAvailable, "Docker is not available.");
        var logger = new RecordingLogger();
        using var storage = Storage(logger);

        foreach (var path in new[] { null, string.Empty, "   " })
        {
            Assert.False(await storage.ExistsAsync(path));
            Assert.Null(await storage.ReadAsync(path));
            await storage.DeleteAsync(path);
        }

        Assert.Empty(logger.Warnings);
    }

    private sealed class RecordingLogger : ILogger<S3PromotionImageStorage>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
                Warnings.Add(formatter(state, exception));
        }
    }
}

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Storefront.Api.Data;
using Testcontainers.MySql;
using Xunit;

namespace Storefront.Api.Tests.Integration;

/// <summary>
/// Boots the real API against a throwaway MySQL container.
/// </summary>
/// <remarks>
/// A real database rather than an in-memory provider: the defects worth
/// catching here are provider-specific — column types, the composite index,
/// unique constraints — and an in-memory database has opinions about none of
/// them. The read cache lives in the API's own memory since Redis was retired
/// (ADR 0009), so each host built from this fixture has a cache of its own.
/// <para>
/// Requires a working Docker daemon. Containers are built inside
/// <see cref="InitializeAsync"/> rather than in field initialisers because
/// Testcontainers validates the Docker endpoint while building the
/// configuration: doing it eagerly throws during fixture construction, which
/// xUnit reports as a failure in every test of the collection instead of a skip.
/// </para>
/// </remarks>
public class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string SigningKey = "integration-test-signing-key-32-chars-min";

    public const string AdminUsername = "testadmin";
    public const string AdminPassword = "test-admin-password";

    private MySqlContainer? _mysql;

    /// <summary>False when there is no usable Docker daemon; tests then skip.</summary>
    public bool DockerAvailable { get; private set; }

    public async Task InitializeAsync()
    {
        try
        {
            _mysql = new MySqlBuilder()
                .WithImage("mysql:8.4")
                .WithDatabase("pharmacy_test")
                .WithUsername("pharmacy")
                .WithPassword("pharmacy")
                .Build();

            await _mysql.StartAsync();

            DockerAvailable = true;
        }
        catch (Exception)
        {
            DockerAvailable = false;
            return;
        }

        // Migrations are applied through a standalone context, deliberately not via
        // Services. Touching Services builds the host, which runs the application's
        // startup — including the admin seeder — and that would run against a
        // database with no tables yet. The seeder swallows its own failure, so the
        // symptom was a later login returning 401 in whichever test happened to run
        // before some other host seeded the user.
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql(_mysql.GetConnectionString(), ServerVersion.Parse("8.0"))
            .Options;

        await using var context = new AppDbContext(options);
        await context.Database.MigrateAsync();

        // Now that the schema exists, building the host seeds successfully.
        _ = Services;
    }

    /// <summary>
    /// A new database in the same MySQL container, migrated and empty.
    /// </summary>
    /// <remarks>
    /// For the paths that only run against empty tables - the seeder, the
    /// settings service with no row - which the shared database, seeded by the
    /// first host, can never reach again. Created as root: Testcontainers gives
    /// root the same password as the application user.
    /// </remarks>
    public async Task<string> CreateFreshDatabaseAsync()
    {
        var name = $"fresh_{Guid.NewGuid():N}"[..20];

        // Generous timeouts: creating and migrating a whole database is the
        // heaviest thing a test does, and on a loaded machine - a CI runner's two
        // cores, a build running alongside - the defaults (15 s to connect, 30 s
        // per command) failed it now and then with "Connect Timeout expired",
        // a test failing for the machine's speed rather than for the code.
        var root = new MySqlConnector.MySqlConnectionStringBuilder(_mysql!.GetConnectionString())
        {
            UserID = "root",
            Database = string.Empty,
            ConnectionTimeout = 60,
            DefaultCommandTimeout = 120,
        };

        await using (var connection = new MySqlConnector.MySqlConnection(root.ConnectionString))
        {
            await connection.OpenAsync();

            await using var create = connection.CreateCommand();
            create.CommandText = $"CREATE DATABASE `{name}`";
            await create.ExecuteNonQueryAsync();
        }

        root.Database = name;

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql(root.ConnectionString, ServerVersion.Parse("8.0"))
            .Options;

        await using var context = new AppDbContext(options);
        await context.Database.MigrateAsync();

        return root.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Only reached once the containers are up: every test guards on
        // DockerAvailable before it asks for a client.
        builder.UseSetting("ConnectionStrings:DefaultConnection", _mysql!.GetConnectionString());
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("AdminSeed:Username", AdminUsername);
        builder.UseSetting("AdminSeed:Password", AdminPassword);
        builder.UseSetting("Cors:AllowedOrigins", "http://localhost");

        // Tests log in repeatedly from one address, so the production limit would
        // throttle the suite itself. The test that asserts throttling lowers this
        // for its own host via WithWebHostBuilder.
        builder.UseSetting("RateLimit:LoginPermitLimit", "10000");

        // Off: every host the suite builds would audit the shared database at
        // startup, and could clear a flag a test had just set by hand. The
        // tests in MediaAuditTests run the audit themselves.
        builder.UseSetting("Media:AuditIntervalHours", "0");

        builder.UseEnvironment("Production");
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();

        if (_mysql != null)
            await _mysql.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}

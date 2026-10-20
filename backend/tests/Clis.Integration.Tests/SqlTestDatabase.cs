using Clis.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Clis.Integration.Tests;

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CLIS_SQL_TESTS") != "required")
        {
            Skip = "SQL Server tests are off. Set CLIS_SQL_TESTS=required and CLIS_TEST_SQL_CONNECTION to run them.";
        }
    }
}

/// <summary>
/// One throwaway database per test class. Works on SQL Server and Azure SQL Database (Entra-only
/// authentication): the database is created through master, migrated, and always dropped on disposal.
/// </summary>
public sealed class SqlTestDatabase : IAsyncDisposable
{
    private const int AzureSqlDatabaseEngineEdition = 5;
    private readonly string connectionString;
    private readonly string masterConnectionString;
    private readonly string name;
    private bool created;

    private SqlTestDatabase(SqlConnectionStringBuilder baseConnection)
    {
        name = $"clis_access_{Guid.NewGuid():N}";
        masterConnectionString = new SqlConnectionStringBuilder(baseConnection.ConnectionString)
        {
            InitialCatalog = "master",
            CommandTimeout = 300
        }.ConnectionString;
        connectionString = new SqlConnectionStringBuilder(baseConnection.ConnectionString) { InitialCatalog = name }.ConnectionString;
    }

    public static bool Required => Environment.GetEnvironmentVariable("CLIS_SQL_TESTS") == "required";

    public static async Task<SqlTestDatabase> CreateAsync()
    {
        var baseConnection = Environment.GetEnvironmentVariable("CLIS_TEST_SQL_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
        {
            throw new InvalidOperationException("CLIS_SQL_TESTS=required needs CLIS_TEST_SQL_CONNECTION; no fallback provider is used.");
        }

        var database = new SqlTestDatabase(new SqlConnectionStringBuilder(baseConnection));
        try
        {
            await database.CreateDatabaseAsync();
            await using var context = database.CreateContext();
            await context.Database.MigrateAsync();
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    public ClisDbContext CreateContext(ILoggerFactory? loggerFactory = null)
    {
        var options = new DbContextOptionsBuilder<ClisDbContext>().UseSqlServer(connectionString);
        if (loggerFactory is not null) options.UseLoggerFactory(loggerFactory);
        return new ClisDbContext(options.Options);
    }

    public async Task<T?> ScalarAsync<T>(string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        var value = await command.ExecuteScalarAsync();
        if (value is null or DBNull)
        {
            return default;
        }

        // SQL Server widens some results (DATALENGTH of max types is bigint), so convert instead of unboxing.
        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return value is T exact ? exact : (T)Convert.ChangeType(value, target, System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public SqlConnection OpenRaw() => new(connectionString);

    public async ValueTask DisposeAsync()
    {
        if (!created) return;
        SqlConnection.ClearAllPools();
        var attempt = 0;
        while (true)
        {
            try
            {
                await using var connection = new SqlConnection(masterConnectionString);
                await connection.OpenAsync();
                if (await EngineEditionAsync(connection) != AzureSqlDatabaseEngineEdition)
                {
                    await ExecuteAsync(connection, $"IF DB_ID(N'{name}') IS NOT NULL ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;");
                }

                await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS [{name}];");
                created = false;
                return;
            }
            catch (SqlException) when (++attempt < 5)
            {
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }
    }

    private async Task CreateDatabaseAsync()
    {
        await using (var connection = new SqlConnection(masterConnectionString))
        {
            await connection.OpenAsync();
            // Azure SQL Database defaults to a costly tier, so pin the cheapest one explicitly.
            var options = await EngineEditionAsync(connection) == AzureSqlDatabaseEngineEdition
                ? " (EDITION = 'Basic', SERVICE_OBJECTIVE = 'Basic')"
                : string.Empty;
            created = true;
            await ExecuteAsync(connection, $"CREATE DATABASE [{name}]{options};");
        }

        // Azure SQL Database can report the database before it accepts logins.
        var deadline = DateTimeOffset.UtcNow.AddMinutes(3);
        while (true)
        {
            try
            {
                await using var probe = new SqlConnection(connectionString);
                await probe.OpenAsync();
                return;
            }
            catch (SqlException) when (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }

    private static async Task<int> EngineEditionAsync(SqlConnection connection)
    {
        await using var command = new SqlCommand("SELECT CONVERT(int, SERVERPROPERTY('EngineEdition'));", connection);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 300 };
        await command.ExecuteNonQueryAsync();
    }
}

/// <summary>Creates the shared test database only when SQL tests are required; skipped runs touch nothing.</summary>
public sealed class SqlDatabaseFixture : IAsyncLifetime
{
    public SqlTestDatabase? Database { get; private set; }

    public async Task InitializeAsync()
    {
        if (SqlTestDatabase.Required)
        {
            Database = await SqlTestDatabase.CreateAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (Database is not null) await Database.DisposeAsync();
    }
}

internal sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset now = start;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan span) => now += span;
}

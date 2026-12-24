using Delivery.Core.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Delivery.Tests.Integration;

[CollectionDefinition(Name)]
public sealed class IntegrationCollection : ICollectionFixture<IntegrationTestFixture>
{
    public const string Name = "Интеграционные тесты (PostgreSQL)";
}

/// <summary>
/// Поднимает приложение целиком на настоящем PostgreSQL: пересоздаёт тестовую БД,
/// передаёт строку подключения через ConnectionStrings__Default, запускает Program.cs
/// (миграции + стартовый импорт Excel) и отдаёт HTTP-клиент к TestServer.
/// </summary>
public sealed class IntegrationTestFixture : IAsyncLifetime
{
    public const string ConnectionStringEnvironmentVariable = "DELIVERY_TEST_CONNECTION";

    private const string DefaultConnectionString =
        "Host=localhost;Port=5432;Database=delivery_test;Username=delivery;Password=delivery_dev_password";

    private string? _previousConnectionString;

    public TestAppFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = DefaultConnectionString;
        }

        await RecreateDatabaseAsync(connectionString);

        _previousConnectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default");
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", connectionString);

        Factory = new TestAppFactory();

        // Обращение к Services поднимает хост и дожидается выполнения DbInitializer (миграции и импорт).
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeded = await db.IpAccessEntries.AnyAsync();
        if (!seeded)
        {
            throw new InvalidOperationException("Стартовый импорт не наполнил тестовую базу.");
        }
    }

    public HttpClient CreateClient() => Factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        BaseAddress = new Uri("http://localhost"),
    });

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        Environment.SetEnvironmentVariable("ConnectionStrings__Default", _previousConnectionString);
    }

    private static async Task RecreateDatabaseAsync(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var database = builder.Database;
        if (string.IsNullOrWhiteSpace(database))
        {
            throw new InvalidOperationException(
                $"В строке подключения {ConnectionStringEnvironmentVariable} не указана база данных.");
        }

        if (!database.EndsWith("_test", StringComparison.OrdinalIgnoreCase) &&
            !database.EndsWith("_tests", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Для пересоздания нужна отдельная БД с суффиксом _test или _tests.");

        // Подключаемся к служебной БД postgres, чтобы пересоздать тестовую БД с нуля.
        builder.Database = "postgres";
        builder.Pooling = false;

        var quotedDatabase = "\"" + database.Replace("\"", "\"\"") + "\"";
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();

        await using (var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {quotedDatabase} WITH (FORCE)", connection))
        {
            await drop.ExecuteNonQueryAsync();
        }

        await using (var create = new NpgsqlCommand($"CREATE DATABASE {quotedDatabase}", connection))
        {
            await create.ExecuteNonQueryAsync();
        }
    }
}

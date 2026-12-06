using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

internal static class TestDatabase
{
    private const string OwnerUsername = "postgres";
    private const string OwnerPassword = "postgres";
    private const string TestUserId = "00000000-0000-4000-8000-00000000c001";
    private const string TestColumnDefaults =
        "ALTER TABLE tn_tenant ALTER COLUMN created_by SET DEFAULT '" + TestUserId + "', ALTER COLUMN modified_by SET DEFAULT '" + TestUserId + "';" +
        "ALTER TABLE tn_settings ALTER COLUMN created_by SET DEFAULT '" + TestUserId + "', ALTER COLUMN modified_by SET DEFAULT '" + TestUserId + "', ALTER COLUMN time_zone SET DEFAULT 'Europe/Kyiv', ALTER COLUMN report_language SET DEFAULT 'uk';" +
        "ALTER TABLE tn_requisites ALTER COLUMN created_by SET DEFAULT '" + TestUserId + "', ALTER COLUMN modified_by SET DEFAULT '" + TestUserId + "';" +
        "ALTER TABLE id_membership ALTER COLUMN created_by SET DEFAULT '" + TestUserId + "', ALTER COLUMN modified_by SET DEFAULT '" + TestUserId + "';" +
        "ALTER TABLE id_membership_division ALTER COLUMN created_by SET DEFAULT '" + TestUserId + "', ALTER COLUMN modified_by SET DEFAULT '" + TestUserId + "', ALTER COLUMN id SET DEFAULT gen_random_uuid();";

    private static readonly string AppConnectionString = new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.Tests.json"))
        .Build()
        .GetConnectionString("DefaultConnection")!;

    private static readonly object MigrateLock = new();

    /// <summary>Створює тестову БД (з іменем name — повторно використовує наявну, міграції ідемпотентні); повертає рядок власника.</summary>
    public static string Create(string? targetMigration = null, string? name = null)
    {
        var connectionString = new NpgsqlConnectionStringBuilder(AppConnectionString)
        {
            Database = name ?? $"medlink_lab_test_{Guid.NewGuid():N}",
            Username = OwnerUsername,
            Password = OwnerPassword
        }.ConnectionString;
        lock (MigrateLock)
        {
            using var db = Context(connectionString);
            db.GetService<IMigrator>().Migrate(targetMigration);
            if (targetMigration == null)
                db.Database.ExecuteSqlRaw(TestColumnDefaults);
        }
        return connectionString;
    }

    /// <summary>Рядок власника для окремої (не ЛІС) бази на тому ж сервері PostgreSQL — напр. база стендів зовнішніх систем.</summary>
    public static string Owner(string database) =>
        new NpgsqlConnectionStringBuilder(AppConnectionString) { Database = database, Username = OwnerUsername, Password = OwnerPassword }.ConnectionString;

    public static string App(string ownerConnectionString)
    {
        var app = new NpgsqlConnectionStringBuilder(AppConnectionString);
        return new NpgsqlConnectionStringBuilder(ownerConnectionString) { Username = app.Username, Password = app.Password }.ConnectionString;
    }

    public static string As(string ownerConnectionString, string username, string password) =>
        new NpgsqlConnectionStringBuilder(ownerConnectionString) { Username = username, Password = password }.ConnectionString;

    public static LisDbContext Context(string connectionString) =>
        new(new DbContextOptionsBuilder<LisDbContext>().UseNpgsql(connectionString).Options);

    public static void Drop(string? connectionString)
    {
        // Фабрика могла впасти до створення БД: рядка підключення (або хоста) ще немає — прибирати нічого, testhost не валимо
        if (string.IsNullOrWhiteSpace(connectionString)) return;
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(builder.Host) || string.IsNullOrWhiteSpace(builder.Database)) return;
        var target = builder.Database;
        using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres", Pooling = false }.ConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{target}\" WITH (FORCE)", connection);
        command.ExecuteNonQuery();
    }
}

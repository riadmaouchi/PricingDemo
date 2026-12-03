using DatabaseMigrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PricingParameters.Adapters.Persistence;

namespace PricingParameters.Api.IntegrationTests;

public sealed class DatabaseMigrationTests(PricingParametersApiFactory factory) : IClassFixture<PricingParametersApiFactory>
{
    private async Task<string> CreateEmptyDatabaseAsync()
    {
        var databaseName = $"migration_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(factory.DatabaseConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = new NpgsqlCommand($"CREATE DATABASE {databaseName}", connection);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        return new NpgsqlConnectionStringBuilder(factory.DatabaseConnectionString) { Database = databaseName }.ConnectionString;
    }

    private static ServiceProvider MigrationServicesFor(string connectionString) =>
        new ServiceCollection()
            .AddDbContext<PricingParametersDbContext>(options => options.UseNpgsql(connectionString, PricingParametersDatabaseSchema.ConfigureNpgsql))
            .BuildServiceProvider();

    [Fact]
    public async Task Migration_command_builds_the_whole_schema_on_an_empty_database_and_is_idempotent()
    {
        var connectionString = await CreateEmptyDatabaseAsync();
        await using var services = MigrationServicesFor(connectionString);

        await services.MigrateDatabaseAsync<PricingParametersDbContext>();
        await services.MigrateDatabaseAsync<PricingParametersDbContext>();

        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PricingParametersDbContext>().Database;
        (await database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
        (await database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken)).ShouldBe(database.GetMigrations());
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var tables = new NpgsqlCommand("SELECT string_agg(table_name, ',' ORDER BY table_name) FROM information_schema.tables WHERE table_schema = 'pricing_parameters'", connection);
        ((string)(await tables.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBe("__EFMigrationsHistory,outbox_messages,underlying_pricing_parameters,underlying_pricing_parameters_revisions");
    }

    [Fact]
    public async Task Nothing_is_created_in_the_shared_public_schema()
    {
        var connectionString = await CreateEmptyDatabaseAsync();
        await using var services = MigrationServicesFor(connectionString);
        await services.MigrateDatabaseAsync<PricingParametersDbContext>();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var publicTables = new NpgsqlCommand("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'", connection);

        ((long)(await publicTables.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBe(0);
    }

    [Fact]
    public async Task Pending_outbox_messages_are_indexed_for_the_dispatcher()
    {
        var connectionString = await CreateEmptyDatabaseAsync();
        await using var services = MigrationServicesFor(connectionString);
        await services.MigrateDatabaseAsync<PricingParametersDbContext>();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var index = new NpgsqlCommand("SELECT indexdef FROM pg_indexes WHERE schemaname = 'pricing_parameters' AND tablename = 'outbox_messages' AND indexdef LIKE '%occurred_at%'", connection);

        ((string)(await index.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldContain("WHERE (dispatched_at IS NULL)");
    }
}

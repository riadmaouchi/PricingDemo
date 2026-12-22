using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using MarketHistory.Adapters.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace MarketHistory.Adapters.IntegrationTests;

public sealed class MarketHistoryDatabase : IAsyncLifetime
{
    private readonly PostgreSqlContainer timescale = new PostgreSqlBuilder("timescale/timescaledb:2.32.2-pg18")
        .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new PostgresAcceptsConnections()))
        .Build();

    public async ValueTask InitializeAsync()
    {
        await timescale.StartAsync();
        await using var context = NewContext();
        await context.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public string ConnectionString => timescale.GetConnectionString();

    public MarketHistoryDbContext NewContext() =>
        new(new DbContextOptionsBuilder<MarketHistoryDbContext>().UseNpgsql(timescale.GetConnectionString(), MarketHistoryDatabaseSchema.ConfigureNpgsql).Options);

    public ValueTask DisposeAsync() => timescale.DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class MarketHistoryDatabaseCollection : ICollectionFixture<MarketHistoryDatabase>
{
    public const string Name = "market history database";
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MarketHistory.Adapters.Persistence;

public sealed class MarketHistoryDbContextDesignTimeFactory : IDesignTimeDbContextFactory<MarketHistoryDbContext>
{
    public MarketHistoryDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<MarketHistoryDbContext>().UseNpgsql("Host=localhost;Database=market_history", MarketHistoryDatabaseSchema.ConfigureNpgsql).Options);
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MarketNews.Adapters.Persistence;

public sealed class MarketNewsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<MarketNewsDbContext>
{
    public MarketNewsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<MarketNewsDbContext>().UseNpgsql("Host=localhost;Database=market_news", MarketNewsDatabaseSchema.ConfigureNpgsql).Options);
}

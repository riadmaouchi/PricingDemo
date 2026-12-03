using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Positions.Adapters.Persistence;

public sealed class PositionsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<PositionsDbContext>
{
    public PositionsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PositionsDbContext>().UseNpgsql("Host=localhost;Database=positions", PositionsDatabaseSchema.ConfigureNpgsql).Options);
}

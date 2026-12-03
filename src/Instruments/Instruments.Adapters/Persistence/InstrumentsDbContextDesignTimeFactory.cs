using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Instruments.Adapters.Persistence;

public sealed class InstrumentsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<InstrumentsDbContext>
{
    public InstrumentsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<InstrumentsDbContext>().UseNpgsql("Host=localhost;Database=instruments", InstrumentsDatabaseSchema.ConfigureNpgsql).Options);
}

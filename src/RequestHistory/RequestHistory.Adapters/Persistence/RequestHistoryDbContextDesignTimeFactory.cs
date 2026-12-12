using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RequestHistory.Adapters.Persistence;

public sealed class RequestHistoryDbContextDesignTimeFactory : IDesignTimeDbContextFactory<RequestHistoryDbContext>
{
    public RequestHistoryDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<RequestHistoryDbContext>().UseNpgsql("Host=localhost;Database=request_history", RequestHistoryDatabaseSchema.ConfigureNpgsql).Options);
}

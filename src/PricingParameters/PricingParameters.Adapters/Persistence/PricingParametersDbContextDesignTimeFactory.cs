using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PricingParameters.Adapters.Persistence;

public sealed class PricingParametersDbContextDesignTimeFactory : IDesignTimeDbContextFactory<PricingParametersDbContext>
{
    public PricingParametersDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PricingParametersDbContext>().UseNpgsql("Host=localhost;Database=pricing-parameters", PricingParametersDatabaseSchema.ConfigureNpgsql).Options);
}

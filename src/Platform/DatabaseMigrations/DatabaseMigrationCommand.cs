using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DatabaseMigrations;

public static class DatabaseMigrationCommand
{
    public const string CommandLineSwitch = "--migrate-database";

    public static bool IsRequested(IReadOnlyCollection<string> commandLineArguments) => commandLineArguments.Contains(CommandLineSwitch);

    public static async Task MigrateDatabaseAsync<TDbContext>(this IServiceProvider services)
        where TDbContext : DbContext
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TDbContext>().Database.MigrateAsync();
    }
}

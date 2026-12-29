namespace Architecture.Tests;

public sealed class LocalHostSettingsTests
{
    [Fact]
    public void The_order_books_of_the_hedges_are_turned_on_for_the_service_that_hedges()
    {
        var statements = File.ReadAllText(Path.Combine(RepositoryFiles.Root(), "src", "Platform", "AppHost", "Program.cs")).Split(';');

        statements.Where(statement => statement.Contains("Quoting__HedgeOrderBooks__Enabled", StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .ShouldContain("Pricing.Silo.csproj");
    }

    [Fact]
    public void The_market_history_keeps_its_data_where_postgresql_18_expects_it()
    {
        var statements = File.ReadAllText(Path.Combine(RepositoryFiles.Root(), "src", "Platform", "AppHost", "Program.cs")).Split(';');
        var marketHistory = statements.Where(statement => statement.Contains("AddPostgres(\"market-history-postgres\")", StringComparison.Ordinal) || statement.Contains("AddDatabase(\"market-history-db\")", StringComparison.Ordinal)).ToArray();

        marketHistory.ShouldNotBeEmpty();
        marketHistory.ShouldNotContain(statement => statement.Contains("WithDataVolume", StringComparison.Ordinal));
        marketHistory.ShouldContain(statement => statement.Contains("\"/var/lib/postgresql\")", StringComparison.Ordinal));
    }
}

namespace Architecture.Tests;

public sealed class LocalHostSettingsTests
{
    [Fact]
    public void The_order_books_of_the_hedges_are_turned_on_for_the_service_that_hedges()
    {
        var statements = File.ReadAllText(Path.Combine(RepositoryFiles.Root(), "src", "Platform", "AppHost", "Program.cs")).Split(';');

        statements.Where(statement => statement.Contains("Quoting__HedgeOrderBooks__Enabled", StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .ShouldContain("AddDotnetProject(\"pricing-silo\"");
    }
}

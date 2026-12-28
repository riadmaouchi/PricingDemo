namespace TokenLedger.UseCases.Tests;

public sealed class BrowseTokenLedgerTests
{
    private readonly TokenLedgerForTests ledger = new();
    private readonly BrowseTokenLedger browse;

    public BrowseTokenLedgerTests() => browse = new BrowseTokenLedger(ledger);

    [Fact]
    public async Task An_account_and_the_audit_are_read_as_the_ledger_holds_them()
    {
        (await browse.FindAccountAsync("desk", TestContext.Current.CancellationToken)).ShouldNotBeNull().Balance.ShouldBe(4m);
        (await browse.FindAccountAsync("nobody", TestContext.Current.CancellationToken)).ShouldBeNull();
        (await browse.AuditAsync(TestContext.Current.CancellationToken)).ShouldBe(TokenLedgerForTests.Audit);
    }

    [Fact]
    public async Task At_least_one_movement_and_never_more_than_two_hundred_are_read()
    {
        foreach (var count in (int[])[-1, 1, 200, 201])
        {
            await browse.ListMovementsAsync("desk", count, TestContext.Current.CancellationToken);
        }

        ledger.CountsRead.ShouldBe([1, 1, 200, 200]);
    }
}

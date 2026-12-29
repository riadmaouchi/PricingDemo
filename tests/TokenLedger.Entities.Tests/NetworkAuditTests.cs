namespace TokenLedger.Entities.Tests;

public sealed class NetworkAuditTests
{
    private static readonly AccountHolding Client = new("client-1", 60m, 10m);
    private static readonly AccountHolding Desk = new("desk", 30m, 0m);
    private static readonly LedgerBook Book = new(100m, [Client, Desk], 0, 7);
    private static readonly NetworkHoldings Copy = new(100m, [Desk, Client]);

    [Fact]
    public void A_copy_with_the_same_tokens_in_the_same_accounts_agrees() =>
        ShouldRead(NetworkAudit.Of(Book, Copy, Book), NetworkAgreement.Agrees, 0);

    [Fact]
    public void An_account_that_holds_or_pledged_something_else_is_named()
    {
        ShouldRead(NetworkAudit.Of(Book, Copy with { Holdings = [Client with { Balance = 59m }, Desk] }, Book), NetworkAgreement.Differs, 0, "client-1");
        ShouldRead(NetworkAudit.Of(Book, Copy with { Holdings = [Client with { Pledged = 9m }, Desk with { Balance = 31m }] }, Book), NetworkAgreement.Differs, 0, "client-1", "desk");
    }

    [Fact]
    public void Tokens_issued_outside_the_accounts_are_a_difference()
    {
        var audit = NetworkAudit.Of(Book, Copy with { TokensIssued = 101m }, Book);

        ShouldRead(audit, NetworkAgreement.Differs, 0);
        (audit.TokensOfTheLedger, audit.TokensOnTheNetwork).ShouldBe((100m, 101m));
    }

    [Fact]
    public void Nothing_is_said_while_movements_wait_or_the_ledger_moves()
    {
        var elsewhere = new NetworkHoldings(90m, []);

        ShouldRead(NetworkAudit.Of(Book, elsewhere, Book with { MovementsWaiting = 2 }), NetworkAgreement.CatchingUp, 2);
        ShouldRead(NetworkAudit.Of(Book with { MovementsWaiting = 1 }, elsewhere, Book), NetworkAgreement.CatchingUp, 0);
        ShouldRead(NetworkAudit.Of(Book, elsewhere, Book with { LatestMovement = 8 }), NetworkAgreement.CatchingUp, 0);
    }

    [Theory]
    [InlineData(31337, "Anvil")]
    [InlineData(84532, "Base Sepolia")]
    [InlineData(560048, "Hoodi")]
    [InlineData(11155111, "Sepolia")]
    public void A_test_network_is_known_by_its_identifier(long chainId, string name) => TestNetworks.NameOf(chainId).ShouldBe(name);

    [Theory]
    [InlineData(1)]
    [InlineData(8453)]
    [InlineData(137)]
    public void A_network_where_tokens_are_worth_money_is_not_a_test_network(long chainId) => TestNetworks.NameOf(chainId).ShouldBeNull();

    private static void ShouldRead(NetworkAudit audit, NetworkAgreement agreement, int waiting, params string[] differing)
    {
        (audit.Agreement, audit.MovementsWaiting).ShouldBe((agreement, waiting));
        audit.AccountsThatDiffer.ShouldBe(differing);
    }
}

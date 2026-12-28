namespace TokenLedger.Entities.Tests;

public sealed class ReserveAuditTests
{
    private static readonly ReserveAudit Balanced = new(100m, 60m, 60m, 40m, 100m, 60m);

    [Fact]
    public void A_reserve_is_balanced_when_accounts_totals_and_movements_agree() =>
        (Balanced.IsBalanced, Balanced.TokensGap, Balanced.ReserveGap).ShouldBe((true, 0m, 0m));

    [Fact]
    public void Any_figure_that_moves_alone_is_a_gap()
    {
        (Balanced with { TokensHeldByAccounts = 61m }).IsBalanced.ShouldBeFalse();
        (Balanced with { TokensHeldByAccounts = 61m }).TokensGap.ShouldBe(1m);
        (Balanced with { DollarsAwaitingIssuance = 41m }).IsBalanced.ShouldBeFalse();
        (Balanced with { DollarsAwaitingIssuance = 41m }).ReserveGap.ShouldBe(-1m);
        (Balanced with { DollarsOfTheMovements = 99m }).IsBalanced.ShouldBeFalse();
        (Balanced with { TokensOfTheMovements = 59m }).IsBalanced.ShouldBeFalse();
    }
}

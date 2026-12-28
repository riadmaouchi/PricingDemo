using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

public sealed class ReadAccountStatementTests
{
    private readonly MarginsForTests margins = new();

    private Task<AccountStatement> ReadAsync(string account) => margins.Statement.ReadAsync(account, TestContext.Current.CancellationToken);

    [Fact]
    public async Task The_statement_gathers_the_account_its_margin_and_its_latest_lines()
    {
        margins.Peg.Status = PegStatus.Lost;
        margins.Ledger.Pledged["client-1"] = 40m;
        margins.Holds("client-1", -1m, 85m);
        var call = new MarginCall("client-1", 60m, MarginsForTests.SundayNight);
        margins.Calls.Open["client-1"] = call;
        await margins.Ledger.RecordAsync(TokenMovement.Pledge(Guid.NewGuid(), "client-1", 40m, new MovementOrigin("alice", MarginsForTests.SundayNight)), TestContext.Current.CancellationToken);
        await margins.Ledger.RecordAsync(TokenMovement.Deposit(Guid.NewGuid(), "client-2", 9m, new MovementOrigin("alice", MarginsForTests.SundayNight)), TestContext.Current.CancellationToken);

        var statement = await ReadAsync("client-1");

        statement.Account.Pledged.ShouldBe(40m);
        statement.Margin.TokensMissing.ShouldBe(60m);
        statement.OpenMarginCall.ShouldBe(call);
        statement.SettlementOpening.IsOpen.ShouldBeFalse();
        statement.Movements.ShouldHaveSingleItem().Kind.ShouldBe(MovementKind.Pledge);
        margins.Calls.Read.ShouldBe([("client-1", true, 1)]);
        margins.Settlements.Filters.ShouldBe([("client-1", false)]);
        margins.Ledger.CountsRead.ShouldBe([ReadAccountStatement.LatestLines]);
    }

    [Fact]
    public async Task A_client_never_seen_has_an_empty_account()
    {
        var statement = await ReadAsync("nobody");

        (statement.Account.AccountId, statement.Account.Balance, statement.OpenMarginCall, statement.Margin.Required).ShouldBe(("nobody", 0m, null, 0m));
    }
}

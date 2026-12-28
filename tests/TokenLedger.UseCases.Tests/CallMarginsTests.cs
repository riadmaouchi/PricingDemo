using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

public sealed class CallMarginsTests
{
    private readonly MarginsForTests margins = new();
    private readonly MarginCallsForTests calls = new();

    public CallMarginsTests() => margins.Peg.Status = PegStatus.Strained;

    private Task<MarginRound> CallAsync() => new CallMargins(calls, margins.Measure, margins.Time).CallAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_client_short_of_collateral_is_called_even_on_a_sunday_night_and_released_once_covered()
    {
        calls.ToMeasure.Add("client-1");
        margins.Holds("client-1", -1m, 95m);
        margins.Ledger.Pledged["client-1"] = 60m;

        (await CallAsync()).ShouldBe(new MarginRound(1, 0, 0));
        calls.Open["client-1"].ShouldBe(new MarginCall("client-1", 40m, MarginsForTests.SundayNight));

        margins.Ledger.Pledged["client-1"] = 90m;
        margins.Time.Advance(TimeSpan.FromMinutes(1));
        (await CallAsync()).ShouldBe(new MarginRound(0, 0, 0));
        calls.Open["client-1"].ShouldBe(new MarginCall("client-1", 10m, MarginsForTests.SundayNight));

        margins.Ledger.Pledged["client-1"] = 100m;
        (await CallAsync()).ShouldBe(new MarginRound(0, 1, 0));
        calls.Open.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_margin_that_cannot_be_measured_neither_opens_nor_closes_a_call()
    {
        calls.ToMeasure.AddRange(["client-1", "client-2"]);
        calls.Open["client-1"] = new MarginCall("client-1", 5m, MarginsForTests.SundayNight);
        margins.Holds("client-1", -1m);
        margins.Holds("client-2", -1m);

        (await CallAsync()).ShouldBe(new MarginRound(0, 0, 2));

        calls.Open.Keys.ShouldBe(["client-1"]);
    }

    [Fact]
    public async Task The_calls_are_read_a_bounded_number_at_a_time()
    {
        var browse = new BrowseMarginCalls(calls);

        await browse.ListAsync("client-1", true, 0, TestContext.Current.CancellationToken);
        await browse.ListAsync(null, false, 1_000, TestContext.Current.CancellationToken);

        calls.Read.ShouldBe([("client-1", true, 1), (null, false, 200)]);
    }
}

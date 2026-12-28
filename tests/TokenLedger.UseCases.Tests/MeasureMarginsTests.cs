using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

public sealed class MeasureMarginsTests
{
    private readonly MarginsForTests margins = new();

    private Task<ClientMargin> MeasureAsync(string client) => margins.Measure.MeasureAsync(client, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(PegStatus.Held, 1)]
    [InlineData(PegStatus.Strained, 5)]
    [InlineData(PegStatus.Unknown, 5)]
    [InlineData(PegStatus.Lost, 15)]
    public async Task The_haircut_of_the_tokens_follows_the_peg_of_the_reference_stablecoin(PegStatus peg, int haircutInPercent)
    {
        margins.Peg.Status = peg;
        margins.Ledger.Pledged["client-1"] = 100m;
        margins.Holds("client-1", -2m, 1_000m);

        (await MeasureAsync("client-1")).ShouldBe(new ClientMargin("client-1", 100m, haircutInPercent / 100m, 2_000m));
    }

    [Fact]
    public async Task A_client_who_sold_nothing_needs_no_market()
    {
        margins.Holds("client-1", 3m);

        (await MeasureAsync("client-1")).Required.ShouldBe(0m);
        (await MeasureAsync("nobody")).ShouldBe(new ClientMargin("nobody", 0m, 0.01m, 0m));

        margins.Stress.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task Each_expiry_is_valued_once_for_all_the_clients()
    {
        var shared = margins.Holds("client-1", -1m, 100m);
        margins.Settlements.Holdings.Add(new OptionHolding("client-2", shared, -3m));
        margins.Holds("client-2", 1m, 40m);
        margins.Holds("client-2", -1m, 5m, "SPX");

        var measured = await margins.Measure.MeasureAsync(["client-1", "client-2"], TestContext.Current.CancellationToken);

        measured.Select(margin => (margin.AccountId, margin.Required)).ShouldBe([("client-1", 100m), ("client-2", 760m)]);
        margins.Stress.Asked.ShouldBe([(new Expiry("BTC", new DateOnly(2027, 1, 29)), 2), (new Expiry("SPX", new DateOnly(2027, 1, 29)), 1)], ignoreOrder: true);
    }

    [Fact]
    public async Task An_expired_option_owes_its_result_at_the_delivery_price_and_is_unknown_until_it_is_published()
    {
        var today = new DateOnly(2026, 12, 27);
        margins.Holds("client-1", -2m, 10m, expiry: today);
        margins.Time.Advance(TimeSpan.FromHours(5) - TimeSpan.FromTicks(1));
        (await MeasureAsync("client-1")).Required.ShouldBe(20m);

        margins.Time.Advance(TimeSpan.FromTicks(1));
        (await MeasureAsync("client-1")).IsMeasured.ShouldBeFalse();

        margins.ExpiredHoldings.KeptPrices[new Expiry("BTC", today)] = 62_500m;
        (await MeasureAsync("client-1")).Required.ShouldBe(1_000m);
    }
}

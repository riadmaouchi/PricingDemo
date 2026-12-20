namespace Quoting.Entities.Tests;

public sealed class DeskHedgeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_hedge_bought_adds_dollar_delta_and_one_sold_takes_it_away_without_any_expiry_nor_vega()
    {
        var bought = new DeskHedge(Guid.NewGuid(), "BTC", HedgeSide.Buy, 2m, 60_000m, "simulated", Now, "alice");
        var sold = bought with { Side = HedgeSide.Sell };

        bought.DollarDelta.ShouldBe(120_000m);
        sold.DollarDelta.ShouldBe(-120_000m);
        sold.Greeks.ShouldBe(new ChainGreeks("BTC", DateOnly.MaxValue, -120_000m, 0m));
    }

    [Fact]
    public void A_hedge_held_by_the_desk_reduces_its_exposure_and_is_never_forgotten_as_expired()
    {
        var exposure = new DeskExposure([new ChainGreeks("BTC", new DateOnly(2026, 12, 25), 120_000m, 10m)]);
        var hedge = new DeskHedge(Guid.NewGuid(), "BTC", HedgeSide.Sell, 2m, 60_000m, "simulated", Now, "alice");

        exposure.Book([hedge.Greeks]);
        exposure.ForgetExpiredChains(Now.AddYears(5));

        exposure.ByUnderlying().ShouldHaveSingleItem().ShouldBe(new UnderlyingExposure("BTC", -120_000m, 0m));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void Nothing_is_hedged_for_no_units(string units) =>
        DeskHedge.RefusalOf(decimal.Parse(units, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(HedgeRefusal.NothingToHedge);

    [Fact]
    public void Some_units_may_be_hedged() => DeskHedge.RefusalOf(0.0001m).ShouldBeNull();
}

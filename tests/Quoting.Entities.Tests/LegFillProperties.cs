using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Quoting.Entities.Tests;

public sealed record PackageFillCase(int[] Ratios, bool[] Buys, int[] TheoreticalValueCents, int PackagePriceCents);

public static class PackageFillArbitrary
{
    public static Arbitrary<PackageFillCase> Cases() =>
        (from count in Gen.Choose(2, 4)
         from ratios in Gen.Choose(1, 10).ArrayOf(count)
         from buys in Gen.Elements(true, false).ArrayOf(count)
         from values in Gen.Frequency((1, Gen.Constant(0)), (6, Gen.Choose(1, 500_000))).ArrayOf(count)
         from price in Gen.Choose(-2_000_000, 2_000_000)
         select new PackageFillCase(ratios, buys, values, price))
        .ToArbitrary();
}

public sealed class LegFillProperties
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);

    [Property(Arbitrary = [typeof(PackageFillArbitrary)], MaxTest = 1_000)]
    public void Every_fillable_package_price_is_split_on_legs_never_below_zero_that_add_up_to_it_exactly(PackageFillCase fillCase)
    {
        var options = fillCase.Ratios.Select((_, index) => new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 50_000m + (index * 5_000m), QuotedRight.Call)).ToArray();
        var strategy = QuotedStrategy.Of("Package", [.. options.Select((option, index) => new StrategyLeg(option, fillCase.Ratios[index], fillCase.Buys[index] ? ClientSide.Buy : ClientSide.Sell))]);
        var inputs = options.Select((option, index) => (option.OptionId, Inputs: new OptionPricingInputs(fillCase.TheoreticalValueCents[index] / 100.0, 5m, ScreenMarket.None)))
            .ToDictionary(pair => pair.OptionId, pair => pair.Inputs);
        var packagePrice = fillCase.PackagePriceCents / 100m;

        if (!strategy.CanBeFilledAt(packagePrice))
        {
            Should.Throw<ArgumentException>(() => strategy.Allocate(Guid.NewGuid(), ClientSide.Buy, 1m, packagePrice, inputs));
            return;
        }

        var fills = strategy.Allocate(Guid.NewGuid(), ClientSide.Buy, 1m, packagePrice, inputs);

        fills.ShouldAllBe(fill => fill.Price >= 0);
        var signedSum = fills.Select((fill, index) => strategy.Legs[index].Sign * strategy.Legs[index].Ratio * fill.Price).Sum();
        Math.Abs(signedSum - packagePrice).ShouldBeLessThan(0.000_000_01m);
    }

    [Fact]
    public void A_package_whose_legs_all_go_one_way_fills_only_on_that_side_of_zero()
    {
        var call = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);
        var put = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 55_000m, QuotedRight.Put);
        var boughtStrangle = QuotedStrategy.Of("Strangle", [new StrategyLeg(put, 1, ClientSide.Buy), new StrategyLeg(call, 1, ClientSide.Buy)]);
        var soldStrangle = QuotedStrategy.Of("Strangle", [new StrategyLeg(put, 1, ClientSide.Sell), new StrategyLeg(call, 1, ClientSide.Sell)]);
        var callSpread = QuotedStrategy.Of("Call spread", [new StrategyLeg(put, 1, ClientSide.Buy), new StrategyLeg(call, 1, ClientSide.Sell)]);

        (boughtStrangle.CanBeFilledAt(0m), boughtStrangle.CanBeFilledAt(-0.01m)).ShouldBe((true, false));
        (soldStrangle.CanBeFilledAt(0m), soldStrangle.CanBeFilledAt(0.01m)).ShouldBe((true, false));
        (callSpread.CanBeFilledAt(-1_000m), callSpread.CanBeFilledAt(1_000m)).ShouldBe((true, true));
        (QuotedStrategy.OfOneOption(call).CanBeFilledAt(0m), QuotedStrategy.OfOneOption(call).CanBeFilledAt(0.01m)).ShouldBe((false, true));
    }

    [Fact]
    public void A_package_traded_far_below_its_value_lowers_every_leg_in_proportion_rather_than_one_below_zero()
    {
        var put = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 55_000m, QuotedRight.Put);
        var call = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);
        var strangle = QuotedStrategy.Of("Strangle", [new StrategyLeg(put, 1, ClientSide.Buy), new StrategyLeg(call, 1, ClientSide.Buy)]);
        var inputs = new Dictionary<Guid, OptionPricingInputs> { [put.OptionId] = new(1_000, 5m, ScreenMarket.None), [call.OptionId] = new(3_000, 5m, ScreenMarket.None) };

        var fills = strangle.Allocate(Guid.NewGuid(), ClientSide.Sell, 1m, 500m, inputs);

        fills.Select(fill => fill.Price).ShouldBe([125m, 375m]);
    }

    [Theory]
    [InlineData(1_000.0, 1, 1_000.0, 0.0)]
    [InlineData(2_000.0, 2, 1_000.0, 500.0)]
    public void A_package_traded_below_its_value_lowers_its_most_valuable_leg_while_that_leg_stays_at_or_above_zero(double packagePrice, int callRatio, double putPrice, double callPrice)
    {
        var put = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 55_000m, QuotedRight.Put);
        var call = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);
        var strangle = QuotedStrategy.Of("Strangle", [new StrategyLeg(put, 1, ClientSide.Buy), new StrategyLeg(call, callRatio, ClientSide.Buy)]);
        var inputs = new Dictionary<Guid, OptionPricingInputs> { [put.OptionId] = new(1_000, 5m, ScreenMarket.None), [call.OptionId] = new(3_000, 5m, ScreenMarket.None) };

        var fills = strangle.Allocate(Guid.NewGuid(), ClientSide.Sell, 1m, (decimal)packagePrice, inputs);

        fills.Select(fill => fill.Price).ShouldBe([(decimal)putPrice, (decimal)callPrice]);
    }

    [Fact]
    public void The_edge_lands_on_the_most_valuable_of_the_legs_whose_price_rises()
    {
        var cheap = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 70_000m, QuotedRight.Call);
        var dear = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
        var sold = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);
        var package = QuotedStrategy.Of("Package", [new StrategyLeg(cheap, 1, ClientSide.Buy), new StrategyLeg(dear, 1, ClientSide.Buy), new StrategyLeg(sold, 1, ClientSide.Sell)]);
        var inputs = new Dictionary<Guid, OptionPricingInputs>
        {
            [cheap.OptionId] = new(500, 5m, ScreenMarket.None),
            [dear.OptionId] = new(3_000, 5m, ScreenMarket.None),
            [sold.OptionId] = new(1_500, 5m, ScreenMarket.None),
        };

        var fills = package.Allocate(Guid.NewGuid(), ClientSide.Buy, 1m, 2_100m, inputs);

        fills.Select(fill => fill.Price).ShouldBe([500m, 3_100m, 1_500m]);
    }

    [Fact]
    public void A_package_price_no_leg_prices_can_add_up_to_is_refused_with_that_price()
    {
        var put = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 55_000m, QuotedRight.Put);
        var call = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);
        var strangle = QuotedStrategy.Of("Strangle", [new StrategyLeg(put, 1, ClientSide.Buy), new StrategyLeg(call, 1, ClientSide.Buy)]);

        Should.Throw<ArgumentException>(() => strangle.Allocate(Guid.NewGuid(), ClientSide.Buy, 1m, -5m, new Dictionary<Guid, OptionPricingInputs>()))
            .Message.ShouldStartWith("No leg prices at or above zero add up to a package price of -5.");
    }

    [Fact]
    public void The_edge_of_a_spread_lands_on_a_leg_whose_price_rises()
    {
        var bought = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);
        var sold = new QuotedOption(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
        var bearSpread = QuotedStrategy.Of("Call spread", [new StrategyLeg(bought, 1, ClientSide.Buy), new StrategyLeg(sold, 1, ClientSide.Sell)]);
        var inputs = new Dictionary<Guid, OptionPricingInputs> { [bought.OptionId] = new(1_500, 5m, ScreenMarket.None), [sold.OptionId] = new(3_000, 5m, ScreenMarket.None) };

        var fills = bearSpread.Allocate(Guid.NewGuid(), ClientSide.Buy, 1m, 2_000m, inputs);

        fills.Select(fill => fill.Price).ShouldBe([5_000m, 3_000m]);
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace Pricing.Entities.Tests;

public sealed partial class VenueTakerFeeTests
{
    [Fact]
    public void The_fee_is_a_share_of_the_underlying_capped_by_a_share_of_the_premium()
    {
        var fee = new VenueTakerFee(0.0003, 0.125);

        fee.InDollars(60_000, 30_000).ShouldBe(18, 1e-9);
        fee.InDollars(60_000, 100).ShouldBe(12.5, 1e-9);
    }

    [Fact]
    public void A_venue_nobody_described_takes_the_fee_of_an_unknown_one()
    {
        VenueTakerFee.Of("kraken").ShouldBe(VenueTakerFee.OfAnUnknownVenue);
        VenueTakerFee.Of(null).ShouldBe(VenueTakerFee.OfAnUnknownVenue);
    }

    [Fact]
    public void The_engine_and_the_desk_take_the_same_fees()
    {
        var desk = File.ReadAllText(Path.Combine(RepositoryRoot(), "web", "packages", "desk-kit", "src", "chains", "crossedMarkets.ts"));
        var fees = FeeOfAVenueOnTheDesk().Matches(desk);

        fees.Count.ShouldBe(4);
        foreach (var fee in fees.Cast<Match>())
        {
            VenueTakerFee.Of(fee.Groups["venue"].Value).ShouldBe(new VenueTakerFee(NumberOf(fee, "underlying"), NumberOf(fee, "premium")), fee.Value);
        }
    }

    private static double NumberOf(Match fee, string group) => double.Parse(fee.Groups[group].Value, CultureInfo.InvariantCulture);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "PricingDemo.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("The solution was not found above the tests.");
        }

        return directory.FullName;
    }

    [GeneratedRegex(@"(?<venue>\w+): \{ ofUnderlying: (?<underlying>[\d.]+), maximumOfPremium: (?<premium>[\d.]+) \}", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1_000)]
    private static partial Regex FeeOfAVenueOnTheDesk();
}

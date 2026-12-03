using FsCheck;
using FsCheck.Fluent;

namespace Pricing.Entities.Tests;

public static class PricingScenarioArbitrary
{
    public static Arbitrary<PricingScenario> Scenarios() =>
        (from spot in Gen.Choose(10, 200_000)
         from strikePercentOfSpot in Gen.Choose(50, 200)
         from volatilityPercent in Gen.Choose(5, 150)
         from riskFreeRatePercent in Gen.Choose(0, 10)
         from dividendYieldPercent in Gen.Choose(0, 5)
         from daysToExpiry in Gen.Choose(7, 730)
         select new PricingScenario(
             spot,
             spot * strikePercentOfSpot / 100.0,
             volatilityPercent / 100.0,
             riskFreeRatePercent / 100.0,
             dividendYieldPercent / 100.0,
             daysToExpiry / 365.0)).ToArbitrary();
}

namespace Pricing.Entities.Tests;

public sealed class ExpiryPricingHoldTests
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly DateOnly NewYear = new(2027, 1, 1);

    private static readonly UnderlyingPricingParameters Underlying = new(0.55, 0.04, 0, 7)
    {
        ExpiryHolds = [new ExpiryPricingHold(Christmas, 0.62, null, null), new ExpiryPricingHold(NewYear, null, 0.05, 0.01)],
    };

    [Fact]
    public void A_chain_is_valued_with_the_volatility_its_expiry_holds_and_the_carry_of_the_underlying()
    {
        Underlying.ForExpiry(Christmas).ShouldBe(new UnderlyingPricingParameters(0.62, 0.04, 0, 7, ForcesVolatility: true, ForcesCarry: false));
    }

    [Fact]
    public void A_chain_is_valued_with_the_carry_its_expiry_holds_and_the_volatility_of_the_underlying()
    {
        Underlying.ForExpiry(NewYear).ShouldBe(new UnderlyingPricingParameters(0.55, 0.05, 0.01, 7, ForcesVolatility: false, ForcesCarry: true));
    }

    [Fact]
    public void An_expiry_without_a_hold_takes_the_underlying_and_keeps_what_the_underlying_forces()
    {
        Underlying.ForExpiry(new DateOnly(2027, 3, 26)).ShouldBe(new UnderlyingPricingParameters(0.55, 0.04, 0, 7));
        (Underlying with { ForcesVolatility = true }).ForExpiry(NewYear).ForcesVolatility.ShouldBeTrue();
        var plain = new UnderlyingPricingParameters(0.5, 0.04, 0, 1);
        plain.ForExpiry(Christmas).ShouldBeSameAs(plain);
    }

    [Fact]
    public void A_half_carry_is_not_a_carry()
    {
        var halfCarry = new UnderlyingPricingParameters(0.55, 0.04, 0, 7) { ExpiryHolds = [new ExpiryPricingHold(Christmas, null, 0.05, null)] };

        halfCarry.ForExpiry(Christmas).ShouldBe(new UnderlyingPricingParameters(0.55, 0.04, 0, 7));
    }
}

using Instruments.Contracts.Grpc;
using Pricing.Adapters.Catalogs;
using Pricing.Entities;

namespace Pricing.Adapters.Tests;

public sealed class ReferenceTickScheduleTests
{
    private static DecimalValue Amount(decimal value) => new() { Units = (long)Math.Truncate(value), Nanos = (int)((value - Math.Truncate(value)) * 1_000_000_000m) };

    private static VenueListing Listing(string venue, string premiumCurrency, decimal baseTick, params (decimal From, decimal Tick)[] steps)
    {
        var listing = new VenueListing { Venue = venue, VenueSymbol = $"{venue}-option", PremiumCurrency = premiumCurrency, BaseTickSize = Amount(baseTick) };
        listing.TickSizeSteps.AddRange(steps.Select(step => new TickSizeStep { FromPrice = Amount(step.From), TickSize = Amount(step.Tick) }));
        return listing;
    }

    [Fact]
    public void Prefers_the_deribit_listing_quoted_in_dollars()
    {
        var contract = new ListedOptionContract();
        contract.VenueListings.Add(Listing("okx", "USDT", 1m));
        contract.VenueListings.Add(Listing("deribit", "BTC", 0.0001m, (0.005m, 0.0005m)));
        contract.VenueListings.Add(Listing("deribit", "USDC", 5m));

        var schedule = GrpcListedOptionChainCatalog.ReferenceTickSchedule(contract).ShouldNotBeNull();

        schedule.BaseTickSize.ShouldBe(5);
        schedule.IsQuotedInUnderlying.ShouldBeFalse();
    }

    [Fact]
    public void Falls_back_on_the_inverse_deribit_listing_and_keeps_its_steps()
    {
        var contract = new ListedOptionContract();
        contract.VenueListings.Add(Listing("deribit", "BTC", 0.0001m, (0.005m, 0.0005m)));

        var schedule = GrpcListedOptionChainCatalog.ReferenceTickSchedule(contract).ShouldNotBeNull();

        schedule.IsQuotedInUnderlying.ShouldBeTrue();
        schedule.Steps.ShouldBe([new PremiumTickStep(0.005, 0.0005)]);
    }

    [Fact]
    public void A_contract_no_venue_lists_anymore_has_no_tick()
    {
        var delisted = Listing("deribit", "BTC", 0.0001m);
        delisted.DelistedAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTimeOffset(DateTimeOffset.UnixEpoch);
        var contract = new ListedOptionContract();
        contract.VenueListings.Add(delisted);

        GrpcListedOptionChainCatalog.ReferenceTickSchedule(contract).ShouldBeNull();
        GrpcListedOptionChainCatalog.ReferenceTickSchedule(contract, DateTimeOffset.UnixEpoch).ShouldBeNull();
        GrpcListedOptionChainCatalog.ReferenceTickSchedule(contract, DateTimeOffset.UnixEpoch.AddSeconds(-1)).ShouldNotBeNull().BaseTickSize.ShouldBe(0.0001);
    }

    [Fact]
    public void The_quantity_step_of_a_venue_is_told_in_units_of_the_underlying_and_delisted_ones_are_left_out()
    {
        var contract = new ListedOptionContract();
        var okx = Listing("okx", "BTC", 0.0001m);
        (okx.MinimumQuantity, okx.ContractMultiplier) = (Amount(1m), Amount(0.01m));
        var deribit = Listing("deribit", "USDC", 5m);
        (deribit.MinimumQuantity, deribit.ContractMultiplier) = (Amount(0.1m), Amount(10m));
        var delisted = Listing("bybit", "USDT", 5m);
        (delisted.MinimumQuantity, delisted.DelistedAt) = (Amount(0.1m), Google.Protobuf.WellKnownTypes.Timestamp.FromDateTimeOffset(DateTimeOffset.UnixEpoch));
        contract.VenueListings.Add(okx);
        contract.VenueListings.Add(deribit);
        contract.VenueListings.Add(delisted);
        contract.VenueListings.Add(Listing("binance", "USDT", 5m));

        GrpcListedOptionChainCatalog.VenueTermsOf(contract).ShouldBe([new VenueTradingTerms("okx", "BTC", 0.01m), new VenueTradingTerms("deribit", "USDC", 0.1m)]);
    }
}

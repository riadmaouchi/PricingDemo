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
}

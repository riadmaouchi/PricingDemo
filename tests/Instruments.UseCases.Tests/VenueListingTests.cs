using Instruments.Entities;
using Microsoft.Extensions.Time.Testing;

namespace Instruments.UseCases.Tests;

public sealed class VenueListingTests
{
    private static readonly DateOnly ChristmasExpiry = new(2026, 12, 25);

    private static VenueListing ListingOn(string venue, string symbol) =>
        new(venue, symbol, "USDT", 1m, 0.01m, TickSizeSchedule.Uniform(5m));

    [Fact]
    public async Task Each_listed_contract_keeps_the_listings_of_the_venues_that_trade_it()
    {
        var contracts = new InMemoryOptionContracts();
        var listOptionChain = new ListOptionChain(contracts, contracts, contracts, new FakeTimeProvider(new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero)));

        await listOptionChain.ExecuteAsync(
            new ListOptionChainCommand(
                "BTC",
                ChristmasExpiry,
                [60_000m],
                [
                    new ListedVenueOption(60_000m, OptionRight.Call, ListingOn("bybit", "BTC-25DEC26-60000-C-USDT")),
                    new ListedVenueOption(60_000m, OptionRight.Call, ListingOn("binance", "BTC-261225-60000-C")),
                    new ListedVenueOption(60_000m, OptionRight.Put, ListingOn("binance", "BTC-261225-60000-P")),
                ]),
            TestContext.Current.CancellationToken);

        var call = contracts.CommittedContracts.Single(contract => contract.Right == OptionRight.Call);
        var put = contracts.CommittedContracts.Single(contract => contract.Right == OptionRight.Put);
        call.VenueListings.Select(listing => listing.Venue).ShouldBe(["bybit", "binance"]);
        put.VenueListings.ShouldHaveSingleItem().VenueSymbol.ShouldBe("BTC-261225-60000-P");
    }

    [Fact]
    public void A_venue_lists_a_contract_only_once()
    {
        var listing = OptionChainListing.ListCallsAndPuts(
            "BTC",
            ChristmasExpiry,
            [60_000m],
            [
                new ListedVenueOption(60_000m, OptionRight.Call, ListingOn("binance", "BTC-261225-60000-C")),
                new ListedVenueOption(60_000m, OptionRight.Call, ListingOn("binance", "BTC-261225-60000-C")),
            ],
            new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero));

        listing.Contracts.Single(contract => contract.Right == OptionRight.Call).VenueListings.Count.ShouldBe(1);
    }
}

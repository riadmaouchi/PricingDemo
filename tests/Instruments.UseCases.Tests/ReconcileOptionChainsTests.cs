using System.Runtime.CompilerServices;
using Instruments.Entities;
using Microsoft.Extensions.Time.Testing;

namespace Instruments.UseCases.Tests;

public sealed class ReconcileOptionChainsTests
{
    private static readonly DateOnly ChristmasExpiry = new(2026, 12, 25);
    private readonly FakeTimeProvider timeProvider = new(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero));
    private readonly InMemoryOptionContracts contracts = new();

    private static VenueListing BinanceCall(decimal strike, decimal tickSize = 5m) =>
        new("binance", $"BTC-261225-{strike}-C", "USDT", 1m, 0.01m, TickSizeSchedule.Uniform(tickSize));

    private static ListOptionChainCommand BinanceOffers(params (decimal Strike, decimal TickSize)[] calls) =>
        new("BTC", ChristmasExpiry, [.. calls.Select(call => call.Strike)], [.. calls.Select(call => new ListedVenueOption(call.Strike, OptionRight.Call, BinanceCall(call.Strike, call.TickSize)))]);

    private static ListOptionChainCommand DeribitOffersInverseAndLinear(decimal strike) =>
        new("BTC", ChristmasExpiry, [strike],
        [
            new ListedVenueOption(strike, OptionRight.Call, new VenueListing("deribit", $"BTC-25DEC26-{strike}-C", "BTC", 1m, 0.1m, TickSizeSchedule.Uniform(0.0001m))),
            new ListedVenueOption(strike, OptionRight.Call, new VenueListing("deribit", $"BTC_USDC-25DEC26-{strike}-C", "USDC", 0.01m, 0.01m, TickSizeSchedule.Uniform(5m))),
        ]);

    private ReconcileOptionChains ReconciliationAgainst(params IOptionChainCatalog[] catalogs) =>
        new(catalogs, new ListOptionChain(contracts, contracts, contracts, timeProvider), contracts, contracts, contracts, timeProvider);

    private VenueListing BinanceListingOfCall(decimal strike) =>
        contracts.CommittedContracts.Single(contract => contract.Strike == strike && contract.Right == OptionRight.Call).VenueListings.Single(listing => listing.Venue == "binance");

    [Fact]
    public async Task First_reconciliation_lists_every_chain_offered_by_the_venues()
    {
        var summary = await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.ListedChains.ShouldBe(1);
        contracts.CommittedContracts.Count.ShouldBe(2);
        BinanceListingOfCall(60_000m).TickSizes.ShouldBe(TickSizeSchedule.Uniform(5m));
    }

    [Fact]
    public async Task Strike_added_by_a_venue_during_the_day_is_listed_on_the_existing_chain()
    {
        await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        var summary = await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m), (65_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.RevisedChains.ShouldBe(1);
        summary.AddedContracts.ShouldBe(2);
        contracts.CommittedContracts.Select(contract => contract.Strike).Distinct().Order().ShouldBe([60_000m, 65_000m]);
        BinanceListingOfCall(65_000m).VenueSymbol.ShouldBe("BTC-261225-65000-C");
        contracts.RevisionNotifications.ShouldHaveSingleItem().Revision.AddedContracts.ShouldBe(2);
    }

    [Fact]
    public async Task Tick_size_changed_by_a_venue_revises_its_listing()
    {
        await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        var summary = await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 1m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.RevisedListings.ShouldBe(1);
        BinanceListingOfCall(60_000m).TickSizes.ShouldBe(TickSizeSchedule.Uniform(1m));
    }

    [Fact]
    public async Task Unchanged_offering_changes_nothing_and_publishes_nothing()
    {
        await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        var summary = await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.RevisedChains.ShouldBe(0);
        contracts.RevisionNotifications.ShouldBeEmpty();
    }

    [Fact]
    public async Task Contract_no_longer_offered_by_an_answering_venue_is_delisted_from_it_but_kept()
    {
        await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m), (65_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        var summary = await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.DelistedListings.ShouldBe(1);
        var delisted = BinanceListingOfCall(65_000m);
        delisted.IsActive.ShouldBeFalse();
        delisted.DelistedAt.ShouldBe(timeProvider.GetUtcNow());
        contracts.CommittedContracts.Count.ShouldBe(4);
    }

    [Fact]
    public async Task Venue_outage_never_delists_what_it_used_to_list()
    {
        await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        var summary = await ReconciliationAgainst(new FailingVenueCatalog("binance"), new VenueCatalogStub("bybit")).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.UnavailableVenues.ShouldBe(["binance"]);
        summary.DelistedListings.ShouldBe(0);
        BinanceListingOfCall(60_000m).IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task Option_listed_by_one_venue_both_inverse_and_linear_keeps_both_listings()
    {
        await ReconciliationAgainst(new VenueCatalogStub("deribit", DeribitOffersInverseAndLinear(60_000m))).ExecuteAsync(TestContext.Current.CancellationToken);

        var listings = contracts.CommittedContracts.Single(contract => contract.Strike == 60_000m && contract.Right == OptionRight.Call).VenueListings;
        listings.Select(listing => listing.PremiumCurrency).Order().ShouldBe(["BTC", "USDC"]);
    }

    [Fact]
    public async Task Reconciling_an_unchanged_inverse_and_linear_offering_again_revises_nothing()
    {
        var deribit = new VenueCatalogStub("deribit", DeribitOffersInverseAndLinear(60_000m));
        await ReconciliationAgainst(deribit).ExecuteAsync(TestContext.Current.CancellationToken);

        var summary = await ReconciliationAgainst(deribit).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.RevisedChains.ShouldBe(0);
        summary.RevisedListings.ShouldBe(0);
    }

    [Fact]
    public async Task Linear_listing_withdrawn_by_a_venue_is_delisted_while_its_inverse_listing_stays()
    {
        await ReconciliationAgainst(new VenueCatalogStub("deribit", DeribitOffersInverseAndLinear(60_000m))).ExecuteAsync(TestContext.Current.CancellationToken);
        var inverseOnly = DeribitOffersInverseAndLinear(60_000m) with { VenueOptions = [DeribitOffersInverseAndLinear(60_000m).VenueOptions!.First()] };

        var summary = await ReconciliationAgainst(new VenueCatalogStub("deribit", inverseOnly)).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.DelistedListings.ShouldBe(1);
        var listings = contracts.CommittedContracts.Single(contract => contract.Strike == 60_000m && contract.Right == OptionRight.Call).VenueListings;
        listings.Single(listing => listing.PremiumCurrency == "BTC").IsActive.ShouldBeTrue();
        listings.Single(listing => listing.PremiumCurrency == "USDC").IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Venue_answering_too_slowly_is_reported_unavailable_while_the_others_are_reconciled()
    {
        var slowVenue = new FailingVenueCatalog("deribit", new VenueCatalogUnavailableException("deribit", new TimeoutException()));

        var summary = await ReconciliationAgainst(slowVenue, new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.UnavailableVenues.ShouldBe(["deribit"]);
        summary.ListedChains.ShouldBe(1);
    }

    [Fact]
    public async Task Contract_offered_again_after_delisting_is_relisted()
    {
        await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m), (65_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);
        await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        var summary = await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m), (65_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.ListedOnVenues.ShouldBe(1);
        BinanceListingOfCall(65_000m).IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task Strikes_offered_on_several_venues_are_consolidated_into_one_chain()
    {
        var bybitPut = new ListOptionChainCommand("btc", ChristmasExpiry, [70_000m], [new ListedVenueOption(70_000m, OptionRight.Put, new VenueListing("bybit", "BTC-25DEC26-70000-P-USDT", "USDT", 1m, 0.01m, TickSizeSchedule.Uniform(5m)))]);

        var summary = await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m))), new VenueCatalogStub("bybit", bybitPut)).ExecuteAsync(TestContext.Current.CancellationToken);

        summary.ListedChains.ShouldBe(1);
        contracts.CommittedContracts.Select(contract => contract.Strike).Distinct().Order().ShouldBe([60_000m, 70_000m]);
        contracts.CommittedContracts.Single(contract => contract.Strike == 70_000m && contract.Right == OptionRight.Put).VenueListings.ShouldHaveSingleItem().Venue.ShouldBe("bybit");
    }

    [Fact]
    public async Task Chains_expired_beyond_the_retention_are_purged()
    {
        await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);
        timeProvider.Advance(TimeSpan.FromDays(30) + PurgeExpiredOptionChains.DefaultRetention + TimeSpan.FromDays(1));

        var purged = await new PurgeExpiredOptionChains(contracts, timeProvider).ExecuteAsync(PurgeExpiredOptionChains.DefaultRetention, TestContext.Current.CancellationToken);

        purged.ShouldBe(2);
        contracts.CommittedContracts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Chains_still_within_the_retention_are_kept()
    {
        await ReconciliationAgainst(new VenueCatalogStub("binance", BinanceOffers((60_000m, 5m)))).ExecuteAsync(TestContext.Current.CancellationToken);
        timeProvider.Advance(TimeSpan.FromDays(60));

        (await new PurgeExpiredOptionChains(contracts, timeProvider).ExecuteAsync(PurgeExpiredOptionChains.DefaultRetention, TestContext.Current.CancellationToken)).ShouldBe(0);
    }

    private sealed class VenueCatalogStub(string venueName, params ListOptionChainCommand[] chains) : IOptionChainCatalog
    {
        public string VenueName => venueName;

        public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var chain in chains)
            {
                await Task.Yield();
                yield return chain;
            }
        }
    }

    private sealed class FailingVenueCatalog(string venueName, Exception? failure = null) : IOptionChainCatalog
    {
        public string VenueName => venueName;

        public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            await Task.FromException(failure ?? new HttpRequestException("Venue unavailable"));
            yield break;
        }
    }
}

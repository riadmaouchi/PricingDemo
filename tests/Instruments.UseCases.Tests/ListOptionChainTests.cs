using Instruments.Entities;
using Microsoft.Extensions.Time.Testing;

namespace Instruments.UseCases.Tests;

public sealed class ListOptionChainTests
{
    private static readonly DateTimeOffset Today = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly ChristmasExpiry = new(2026, 12, 25);

    private readonly InMemoryOptionContracts contracts = new();
    private readonly ListOptionChain listOptionChain;

    public ListOptionChainTests() =>
        listOptionChain = new ListOptionChain(contracts, contracts, contracts, new FakeTimeProvider(Today));

    [Fact]
    public async Task Listing_a_chain_lists_a_call_and_a_put_for_every_distinct_strike()
    {
        var listing = await listOptionChain.ExecuteAsync(new ListOptionChainCommand(" btc ", ChristmasExpiry, [70_000m, 50_000m, 70_000m]), TestContext.Current.CancellationToken);

        listing.IsAccepted.ShouldBeTrue();
        contracts.CommittedContracts.Select(contract => contract.Symbol).ShouldBe(
        [
            "BTC-20261225-C-50000", "BTC-20261225-P-50000",
            "BTC-20261225-C-70000", "BTC-20261225-P-70000",
        ]);
        contracts.CommittedListingNotifications.ShouldBe([new OptionChainKey("BTC", ChristmasExpiry)]);
    }

    [Fact]
    public async Task Listing_an_already_listed_chain_is_rejected_without_publishing_anything()
    {
        await listOptionChain.ExecuteAsync(new ListOptionChainCommand("BTC", ChristmasExpiry, [60_000m]), TestContext.Current.CancellationToken);

        var second = await listOptionChain.ExecuteAsync(new ListOptionChainCommand("btc", ChristmasExpiry, [65_000m]), TestContext.Current.CancellationToken);

        second.Rejection.ShouldBe(OptionContractRejection.ChainAlreadyListed);
        contracts.CommittedContracts.Count.ShouldBe(2);
        contracts.CommittedListingNotifications.Count.ShouldBe(1);
    }

    public static TheoryData<string, DateOnly, decimal[], OptionContractRejection> InvalidChains => new()
    {
        { " ", ChristmasExpiry, [60_000m], OptionContractRejection.UnderlyingSymbolMissing },
        { "BTC", ChristmasExpiry, [], OptionContractRejection.NoStrikeProvided },
        { "BTC", ChristmasExpiry, [60_000m, 0m], OptionContractRejection.StrikeNotPositive },
        { "BTC", new DateOnly(2026, 11, 25), [60_000m], OptionContractRejection.ExpiryNotInFuture },
        { "BTC", ChristmasExpiry, [.. Enumerable.Range(1, OptionChainListing.MaximumStrikesPerChain + 1).Select(strike => (decimal)strike)], OptionContractRejection.ChainTooLarge },
    };

    [Theory]
    [MemberData(nameof(InvalidChains))]
    public async Task Invalid_chain_is_rejected_and_nothing_is_committed(string underlying, DateOnly expiry, decimal[] strikes, OptionContractRejection expectedRejection)
    {
        var listing = await listOptionChain.ExecuteAsync(new ListOptionChainCommand(underlying, expiry, strikes), TestContext.Current.CancellationToken);

        listing.Rejection.ShouldBe(expectedRejection);
        contracts.CommittedContracts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Chain_with_exactly_the_maximum_strike_count_is_accepted()
    {
        var strikes = Enumerable.Range(1, OptionChainListing.MaximumStrikesPerChain).Select(strike => (decimal)strike).ToArray();

        var listing = await listOptionChain.ExecuteAsync(new ListOptionChainCommand("ETH", ChristmasExpiry, strikes), TestContext.Current.CancellationToken);

        listing.IsAccepted.ShouldBeTrue();
    }

    [Fact]
    public async Task Browsing_pages_through_contracts_by_symbol_and_clamps_the_page_size()
    {
        await listOptionChain.ExecuteAsync(new ListOptionChainCommand("BTC", ChristmasExpiry, [50_000m, 60_000m]), TestContext.Current.CancellationToken);
        var browse = new BrowseOptionContracts(contracts);

        var firstPage = await browse.ListPageAsync("btc", null, 0, TestContext.Current.CancellationToken);
        var secondPage = await browse.ListPageAsync("btc", firstPage[^1].Symbol, 3, TestContext.Current.CancellationToken);

        firstPage.Select(contract => contract.Symbol).ShouldBe(["BTC-20261225-C-50000"]);
        secondPage.Select(contract => contract.Symbol).ShouldBe(["BTC-20261225-C-60000", "BTC-20261225-P-50000", "BTC-20261225-P-60000"]);
    }

    [Fact]
    public async Task Underlyings_are_suggested_from_the_typed_prefix_whatever_its_case()
    {
        foreach (var underlying in new[] { "BTC", "BNB", "ETH", "XRP" })
        {
            await listOptionChain.ExecuteAsync(new ListOptionChainCommand(underlying, ChristmasExpiry, [100m]), TestContext.Current.CancellationToken);
        }

        var browse = new BrowseOptionContracts(contracts);

        (await browse.ListUnderlyingSymbolsAsync(" b", 20, TestContext.Current.CancellationToken)).ShouldBe(["BNB", "BTC"]);
        (await browse.ListUnderlyingSymbolsAsync(null, 20, TestContext.Current.CancellationToken)).ShouldBe(["BNB", "BTC", "ETH", "XRP"]);
    }

    [Fact]
    public async Task Underlying_suggestions_are_bounded_whatever_the_requested_limit()
    {
        foreach (var underlying in new[] { "BTC", "BNB", "ETH" })
        {
            await listOptionChain.ExecuteAsync(new ListOptionChainCommand(underlying, ChristmasExpiry, [100m]), TestContext.Current.CancellationToken);
        }

        var browse = new BrowseOptionContracts(contracts);

        (await browse.ListUnderlyingSymbolsAsync(null, 0, TestContext.Current.CancellationToken)).ShouldBe(["BNB"]);
        (await browse.ListUnderlyingSymbolsAsync(null, 1_000, TestContext.Current.CancellationToken)).Count.ShouldBe(3);
    }

    [Fact]
    public async Task A_chain_listed_at_the_same_time_by_another_instance_is_rejected_as_already_listed()
    {
        contracts.AnotherInstanceCommitsFirst = true;

        var listing = await listOptionChain.ExecuteAsync(new ListOptionChainCommand("BTC", ChristmasExpiry, [60_000m]), TestContext.Current.CancellationToken);

        listing.Rejection.ShouldBe(OptionContractRejection.ChainAlreadyListed);
        contracts.CommittedListingNotifications.ShouldBeEmpty();
    }
}

using Orleans.TestingHost;
using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class RequestsKeptAsSnapshotsTests : IAsyncLifetime
{
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(15);

    private readonly TestCluster cluster = new TestClusterBuilder(initialSilosCount: 2)
        .AddSiloBuilderConfigurator<PricingSiloConfigurator>()
        .AddSiloBuilderConfigurator<RequestsKeptAsSnapshots>()
        .Build();

    private sealed class RequestsKeptAsSnapshots : ISiloConfigurator
    {
        public void Configure(ISiloBuilder siloBuilder) => siloBuilder.AddQuoteStreamSnapshots();
    }

    public async ValueTask InitializeAsync() => await cluster.DeployAsync();

    public async ValueTask DisposeAsync() => await cluster.DisposeAsync();

    [Fact]
    public async Task A_request_comes_back_with_its_decisions_and_goes_on_quoting()
    {
        var stream = await OpenOnQuotedChainAsync("SNAPQUOTESON");
        await DescribedAsync(stream, view => view.Ask is not null);
        await stream.AdjustAutomaticPricingAsync(3, 1, "alice");
        var before = await stream.DescribeAsync();

        var after = await RestoredAfterDeactivationAsync(stream);
        await stream.AdjustAutomaticPricingAsync(4, 0, "alice");

        after.Decisions.Select(decision => (decision.Kind, decision.DecidedBy)).ShouldBe([.. before.Decisions.Select(decision => (decision.Kind, decision.DecidedBy)), ("Restored", "desk")]);
        (await DescribedAsync(stream, view => view is { HalfSpreadInTicks: 4, Bid: not null })).QuoteVersion.ShouldBeGreaterThan(before.QuoteVersion);
    }

    [Fact]
    public async Task A_trade_the_broker_could_not_take_is_published_once_when_its_request_comes_back()
    {
        var stream = await OpenOnQuotedChainAsync("SNAPOUTBOX");
        var requestId = stream.GetPrimaryKey();
        var quoted = await DescribedAsync(stream, view => view.Ask is not null);
        PublishedTradesForTests.Shared.MakeUnreachableFor(requestId);

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);
        PublishedTradesForTests.Shared.Of(requestId).ShouldBeEmpty();
        PublishedTradesForTests.Shared.MakeReachableFor(requestId);
        var restored = await RestoredAfterDeactivationAsync(stream);
        await DescribedAsync(stream, _ => PublishedTradesForTests.Shared.SettledOf(requestId).Count > 0);

        (outcome.IsAccepted, restored.Status).ShouldBe((true, "Accepted"));
        PublishedTradesForTests.Shared.Of(requestId).ShouldHaveSingleItem().MessageId.ShouldBe(outcome.TradeId.ToString());
        JournalRetentionForTests.Shared.Of(stream.GetGrainId()).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_request_is_written_to_the_grain_storage_and_never_to_the_journal()
    {
        var stream = await OpenOnQuotedChainAsync("SNAPNOJOURNAL");
        PricingSiloConfigurator.JournalSharedBySilos.MakeUnwritableFor(stream.GetPrimaryKey());
        var quoted = await DescribedAsync(stream, view => view.Ask is not null);

        (await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null)).IsAccepted.ShouldBeTrue();
    }

    private async Task<IQuoteStreamGrain> OpenOnQuotedChainAsync(string underlyingSymbol)
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        var stream = cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        await stream.OpenAsync(new StreamRequest($"client-{Guid.NewGuid():N}", call.OptionId, underlyingSymbol, expiry, 60_000m, "Call", 10m));
        return stream;
    }

    private static async Task<QuoteStreamView> RestoredAfterDeactivationAsync(IQuoteStreamGrain stream)
    {
        await stream.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        return await DescribedAsync(stream, view => view.Decisions.Any(decision => decision.Kind == "Restored"));
    }

    private static async Task<QuoteStreamView> DescribedAsync(IQuoteStreamGrain stream, Func<QuoteStreamView, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (true)
        {
            if (await stream.DescribeAsync() is var view && isExpected(view))
            {
                return view;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }
}

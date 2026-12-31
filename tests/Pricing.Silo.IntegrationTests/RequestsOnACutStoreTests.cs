using Orleans.Journaling;
using Orleans.TestingHost;
using Pricing.Contracts;
using Pricing.Entities;
using Pricing.Grains.Tests;
using Quoting.Contracts;

namespace Pricing.Silo.IntegrationTests;

public sealed class RequestsOnACutStoreTests : IAsyncLifetime
{
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(30);
    private static CutDeskStore? storeOfTheSilo;

    private readonly CutDeskStore store = new();
    private TestCluster? cluster;

    private sealed class JournalThroughTheProxy : ISiloConfigurator
    {
        public void Configure(ISiloBuilder silo) =>
            PricingSiloConfigurator.ConfigureWithTheJournalOf(
                silo,
                journaled => journaled.AddRedisJournalStorage(journal => journal.ConfigurationOptions = storeOfTheSilo!.ConnectionThroughTheProxy()));
    }

    public async ValueTask InitializeAsync()
    {
        await store.StartAsync();
        storeOfTheSilo = store;
        cluster = new TestClusterBuilder(initialSilosCount: 1).AddSiloBuilderConfigurator<JournalThroughTheProxy>().Build();
        await cluster.DeployAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (cluster is not null)
        {
            await cluster.DisposeAsync();
        }

        await store.DisposeAsync();
    }

    [Fact]
    public async Task A_request_whose_opening_was_cut_opens_when_it_is_asked_again()
    {
        var opened = await QuotedStreamAsync("CUTBEFOREOPENING");
        await store.HoldTheAnswersAsync();
        var (stream, request) = await UnopenedAsync("CUTOPENING");
        var opening = stream.OpenAsync(request);
        await store.CutAsync();
        await store.ReleaseTheAnswersAsync();
        await store.RepairAsync();

        try
        {
            await opening;
        }
        catch (Exception interruption) when (interruption is not TimeoutException)
        {
            await stream.OpenAsync(request);
        }

        (await DescribedAsync(stream, view => view.Ask is not null)).Status.ShouldBe("Streaming");
        (await opened.DescribeAsync()).Status.ShouldBe("Streaming");
    }

    [Fact]
    public async Task A_request_quotes_again_after_a_cut_and_never_gives_a_version_twice()
    {
        var stream = await QuotedStreamAsync("CUTQUOTING");
        var before = await stream.DescribeAsync();

        await store.CutAsync();
        await MoveTheSpotAsync("CUTQUOTING", 60_500);
        await store.RepairAsync();
        await MoveTheSpotAsync("CUTQUOTING", 61_000);

        var after = await DescribedAsync(stream, view => view.Ask > before.Ask && view.QuoteVersion > before.QuoteVersion);
        after.Status.ShouldBe("Streaming");
    }

    [Fact]
    public async Task A_trade_recorded_by_a_store_cut_before_its_answer_is_never_told_as_refused_and_is_booked_once()
    {
        var stream = await QuotedStreamAsync("CUTTRADE");
        await MoveTheSpotAsync("CUTTRADE", 60_000);
        await UntilItsJournalAnsweredAsync(stream);
        var quoted = await stream.DescribeAsync();

        await store.HoldTheAnswersAsync();
        var accepting = stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);
        await UntilTheTradeIsRecordedAsync(accepting);
        await store.CutAsync();
        await store.ReleaseTheAnswersAsync();
        await store.RepairAsync();

        var outcome = await accepting;
        (outcome.IsAccepted || outcome.Rejection == AcceptanceOutcome.Unconfirmed).ShouldBeTrue(outcome.ToString());
        var settled = await DescribedAsync(stream, view => view.Status == "Accepted");
        await UntilAsync(() => Task.FromResult(PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).Count > 0));
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldHaveSingleItem().Trade.TradeId.ShouldBe(settled.TradeId.ShouldNotBeNull());
    }

    [Fact]
    public async Task A_hit_refused_while_the_store_is_silent_is_unconfirmed_and_never_an_error_of_the_store()
    {
        var stream = await QuotedStreamAsync("CUTREFUSAL");
        var quoted = await stream.DescribeAsync();

        await store.HoldTheAnswersAsync();
        var pulling = stream.PullAsync("trader-1");
        await UntilAsync(() => store.HoldsAsync("Pulled"));
        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        outcome.ShouldBe(new AcceptanceOutcome(false, AcceptanceOutcome.Unconfirmed, null, null));
        await Should.ThrowAsync<IOException>(pulling);
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
    }

    private static Task UntilItsJournalAnsweredAsync(IQuoteStreamGrain stream) => stream.AssignAsync("trader-1", "trader-1");

    private Task UntilTheTradeIsRecordedAsync(Task<AcceptanceOutcome> accepting) =>
        UntilAsync(async () => accepting.IsCompleted
            ? throw new InvalidOperationException($"The hit was answered before its trade was recorded: {await accepting}")
            : await store.HoldsAsync("Accepted"));

    private Task MoveTheSpotAsync(string underlyingSymbol, double spot) =>
        cluster!.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", spot, TestClock.Current.GetUtcNow());

    private async Task<(IQuoteStreamGrain Stream, StreamRequest Request)> UnopenedAsync(string underlyingSymbol)
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await MoveTheSpotAsync(underlyingSymbol, 60_000);
        return (cluster!.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid()), new StreamRequest($"client-{Guid.NewGuid():N}", call.OptionId, underlyingSymbol, expiry, 60_000m, "Call", 10m));
    }

    private async Task<IQuoteStreamGrain> QuotedStreamAsync(string underlyingSymbol)
    {
        var (stream, request) = await UnopenedAsync(underlyingSymbol);
        await stream.OpenAsync(request);
        await DescribedAsync(stream, view => view.Ask is not null);
        return stream;
    }

    private static async Task<QuoteStreamView> DescribedAsync(IQuoteStreamGrain stream, Func<QuoteStreamView, bool> isExpected)
    {
        QuoteStreamView? described = null;
        await UntilAsync(async () =>
        {
            try
            {
                described = await stream.DescribeAsync();
                return isExpected(described);
            }
            catch (Exception reloading) when (reloading is not (TimeoutException or QuoteStreamUnavailableException))
            {
                return false;
            }
        });
        return described!;
    }

    private static async Task UntilAsync(Func<Task<bool>> isTrue)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (!await isTrue())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }
}

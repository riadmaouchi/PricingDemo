using System.Diagnostics;
using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class TradeTracingTests(PricingClusterFixture fixture)
{
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task The_trade_is_published_within_the_trace_of_the_client_who_hit_the_price()
    {
        using var listener = new ActivityListener();
        listener.ShouldListenTo = _ => true;
        listener.Sample = (ref _) => ActivitySamplingResult.AllDataAndRecorded;
        ActivitySource.AddActivityListener(listener);
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey("RFSTRACE", expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define("RFSTRACE", new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("RFSTRACE").QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        await stream.OpenAsync(new StreamRequest($"client-{Guid.NewGuid():N}", call.OptionId, "RFSTRACE", expiry, 60_000m, "Call", 1m));
        var quoted = await QuotedAsync(stream);

        using var hit = new Activity("client hits the price").Start();
        (await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null)).IsAccepted.ShouldBeTrue();
        hit.Stop();

        var published = PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldHaveSingleItem();
        PublishedTradesForTests.Shared.TraceOf(published.MessageId).ShouldBe(hit.TraceId);
    }

    private static async Task<QuoteStreamView> QuotedAsync(IQuoteStreamGrain stream)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        await foreach (var view in stream.WatchAsync(timeout.Token))
        {
            if (view is { Ask: not null })
            {
                return view;
            }
        }

        throw new InvalidOperationException("The stream ended before a quote.");
    }
}

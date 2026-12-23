using MarketData.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Pricing.Adapters.MessageHandlers;
using Pricing.Contracts;

namespace Pricing.Adapters.Tests;

public sealed class MarketDataIngestionTests
{
    private static readonly DateTimeOffset QuotedAt = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_spot_tick_reaches_the_grain_of_its_underlying_once_the_handler_has_acknowledged_it()
    {
        var underlying = Substitute.For<IUnderlyingGrain>();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        underlying.QuoteVenueSpotAsync("binance", 60_000, QuotedAt).Returns(_ =>
        {
            reached.TrySetResult();
            return Task.CompletedTask;
        });
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IUnderlyingGrain>("BTC").Returns(underlying);
        var handler = new VenueSpotTickHandler(new MarketDataIngestion(grains, NullLogger<MarketDataIngestion>.Instance));

        var handled = handler.HandleAsync(new VenueSpotTick("BTC", "binance", 60_000, QuotedAt), TestContext.Current.CancellationToken);

        handled.IsCompletedSuccessfully.ShouldBeTrue();
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_chain_quote_tick_reaches_the_grain_of_its_underlying_for_its_expiry_and_a_failure_is_only_logged()
    {
        var underlying = Substitute.For<IUnderlyingGrain>();
        var reached = new TaskCompletionSource<DateOnly>(TaskCreationOptions.RunContinuationsAsynchronously);
        underlying.QuoteOptionChainMarketAsync(Arg.Any<DateOnly>(), Arg.Any<OptionChainMarketQuotes>()).Returns(call =>
        {
            reached.TrySetResult(call.Arg<DateOnly>());
            return Task.FromException(new InvalidOperationException("grain away"));
        });
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IUnderlyingGrain>("ETH").Returns(underlying);
        var ingestion = new MarketDataIngestion(grains, NullLogger<MarketDataIngestion>.Instance);
        var handler = new OptionChainQuotesTickHandler(ingestion);

        await handler.HandleAsync(new OptionChainQuotesTick("ETH", new DateOnly(2026, 12, 25), "deribit", QuotedAt, []), TestContext.Current.CancellationToken);

        (await reached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).ShouldBe(new DateOnly(2026, 12, 25));
        await WaitUntilAsync(() => ingestion.ChainQuotes.PendingKeys == 0);
    }

    [Fact]
    public async Task Each_traded_second_reaches_the_grain_of_its_underlying_whole_even_when_seconds_of_one_venue_follow_each_other_fast()
    {
        var underlying = Substitute.For<IUnderlyingGrain>();
        var received = new List<TradedSecondReading>();
        var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        underlying.RecordVenueTradedSecondAsync(Arg.Any<TradedSecondReading>()).Returns(call =>
        {
            lock (received)
            {
                received.Add(call.Arg<TradedSecondReading>());
                if (received.Count == 2)
                {
                    both.TrySetResult();
                }
            }

            return Task.CompletedTask;
        });
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IUnderlyingGrain>("BTC").Returns(underlying);
        var handler = new VenueTradedSecondHandler(new MarketDataIngestion(grains, NullLogger<MarketDataIngestion>.Instance));

        await handler.HandleAsync(new VenueTradedSecond("BTC", "binance", QuotedAt, 2.5, 59_990, 60_010, 60_001.5, 7), TestContext.Current.CancellationToken);
        await handler.HandleAsync(new VenueTradedSecond("BTC", "binance", QuotedAt.AddSeconds(1), 1, 60_000, 60_000, 60_000, 1), TestContext.Current.CancellationToken);

        await both.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        received.OrderBy(second => second.StartsAt).ShouldBe(
        [
            new TradedSecondReading("binance", QuotedAt, 2.5, 59_990, 60_010, 60_001.5, 7),
            new TradedSecondReading("binance", QuotedAt.AddSeconds(1), 1, 60_000, 60_000, 60_000, 1),
        ]);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }
}

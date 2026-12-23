using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using MarketData.Adapters;
using MarketData.Adapters.FeedSharing;
using MarketData.Adapters.Publishing;
using MarketData.Contracts;
using MarketData.Entities;
using Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MarketData.Feeder.Tests;

public sealed class MessagingPublicationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);

    private static MarketDataMetrics Metrics() =>
        new(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());

    private static OptionChainQuotes Chain() =>
        new("BTC", new DateOnly(2026, 12, 25), "deribit", Now, [new ListedOptionQuote("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 100m, 110m, null, 0.55)]);

    [Fact]
    public async Task A_broker_that_cannot_be_reached_defers_the_publication_instead_of_stopping_the_feeder()
    {
        var broker = new BrokerForTests(new InvalidOperationException("can not start to connect nats server"));

        (await new MessagingVenueSpotPublisher(broker, Metrics(), NullLogger<MessagingVenueSpotPublisher>.Instance)
            .PublishAsync(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"), TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await new MessagingOptionChainQuotesPublisher(broker, Options.Create(new MarketDataEdgeOptions()), Metrics(), NullLogger<MessagingOptionChainQuotesPublisher>.Instance)
            .PublishAsync(Chain(), TestContext.Current.CancellationToken)).ShouldBeFalse();
    }

    [Fact]
    public async Task With_the_edge_a_chain_goes_to_its_partition_with_the_headers_the_edge_reads_without_decoding()
    {
        var broker = new BrokerForTests(null);
        var chain = Chain();
        var publisher = new MessagingOptionChainQuotesPublisher(
            broker, Options.Create(new MarketDataEdgeOptions { Enabled = true, Partitions = 64 }), Metrics(), NullLogger<MessagingOptionChainQuotesPublisher>.Instance);

        (await publisher.PublishAsync(chain, TestContext.Current.CancellationToken)).ShouldBeTrue();

        var chainKey = MessagingOptionChainQuotesPublisher.PartitionedChainKey(chain);
        var (topic, headers) = broker.WithHeaders.ShouldHaveSingleItem();
        topic.ShouldBe(MarketDataTopics.OptionChainQuotesOfPartition(ChainPartitions.PartitionOf(chainKey, 64)).Name);
        headers[OptionChainQuotesHeaders.Venue].ShouldBe(chain.Venue);
        headers[OptionChainQuotesHeaders.Chain].ShouldBe(chainKey);
        long.Parse(headers[OptionChainQuotesHeaders.NewestQuote], System.Globalization.CultureInfo.InvariantCulture)
            .ShouldBe(chain.Quotes.Select(quote => quote.QuotedAt ?? chain.QuotedAt).Max().UtcTicks);
    }

    [Fact]
    public async Task A_reachable_broker_takes_the_spot_and_the_chain()
    {
        var broker = new BrokerForTests(null);

        (await new MessagingVenueSpotPublisher(broker, Metrics(), NullLogger<MessagingVenueSpotPublisher>.Instance)
            .PublishAsync(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"), TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await new MessagingOptionChainQuotesPublisher(broker, Options.Create(new MarketDataEdgeOptions()), Metrics(), NullLogger<MessagingOptionChainQuotesPublisher>.Instance)
            .PublishAsync(Chain(), TestContext.Current.CancellationToken)).ShouldBeTrue();

        broker.Keys.ShouldBe(["BTC|binance", Chain().ChainKey]);
    }

    [Fact]
    public async Task A_deferred_publication_is_counted_and_logged_with_its_cause_and_never_counted_as_published()
    {
        var meterFactory = new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>();
        using var measurements = new MeasurementsOf(meterFactory);
        var metrics = new MarketDataMetrics(meterFactory);
        var failure = new InvalidOperationException("can not start to connect nats server");
        var broker = new BrokerForTests(failure);
        var spotLog = new RecordingLogger<MessagingVenueSpotPublisher>();
        var chainLog = new RecordingLogger<MessagingOptionChainQuotesPublisher>();

        await new MessagingVenueSpotPublisher(broker, metrics, spotLog).PublishAsync(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"), TestContext.Current.CancellationToken);
        await new MessagingOptionChainQuotesPublisher(broker, Options.Create(new MarketDataEdgeOptions()), metrics, chainLog).PublishAsync(Chain(), TestContext.Current.CancellationToken);

        measurements.Recorded.Select(measurement => (measurement.Instrument, measurement.Topic)).ShouldBe(
            [("market_data.publications_deferred", "market-data.venue-spot-ticks"), ("market_data.publications_deferred", "market-data.option-chain-quotes")]);
        spotLog.Entries.ShouldHaveSingleItem().ShouldBe((LogLevel.Warning, failure, "Broker unavailable: spot of BTC on binance not published, sent again with its next tick"));
        chainLog.Entries.ShouldHaveSingleItem().Exception.ShouldBe(failure);
        chainLog.Entries[0].Message.ShouldContain(Chain().ChainKey);
    }

    [Fact]
    public async Task A_publication_the_broker_took_is_counted_once()
    {
        var meterFactory = new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>();
        using var measurements = new MeasurementsOf(meterFactory);
        var metrics = new MarketDataMetrics(meterFactory);
        var broker = new BrokerForTests(null);

        await new MessagingVenueSpotPublisher(broker, metrics, NullLogger<MessagingVenueSpotPublisher>.Instance).PublishAsync(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"), TestContext.Current.CancellationToken);
        await new MessagingOptionChainQuotesPublisher(broker, Options.Create(new MarketDataEdgeOptions()), metrics, NullLogger<MessagingOptionChainQuotesPublisher>.Instance).PublishAsync(Chain(), TestContext.Current.CancellationToken);

        measurements.Recorded.Select(measurement => measurement.Instrument).ShouldBe(
            ["market_data.venue_spot.publications", "market_data.option_chain_quotes.publications", "market_data.option_chain_quotes.options"]);
    }

    [Fact]
    public async Task A_feeder_shutting_down_stops_publishing_at_once()
    {
        using var shutdown = new CancellationTokenSource();
        await shutdown.CancelAsync();
        var broker = new BrokerForTests(new OperationCanceledException(shutdown.Token));

        await Should.ThrowAsync<OperationCanceledException>(async () =>
            await new MessagingVenueSpotPublisher(broker, Metrics(), NullLogger<MessagingVenueSpotPublisher>.Instance)
                .PublishAsync(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"), shutdown.Token));
    }

    [Fact]
    public async Task A_traded_second_goes_out_whole_keyed_by_underlying_and_venue_and_a_refused_one_is_deferred_and_counted()
    {
        var second = new TradedSecond("BTC", "binance", Now, 2.5, 59_990, 60_010, 60_001.5, 7);
        var broker = new BrokerForTests(null);

        (await new MessagingVenueTradedVolumePublisher(broker, Metrics(), NullLogger<MessagingVenueTradedVolumePublisher>.Instance)
            .PublishAsync(second, TestContext.Current.CancellationToken)).ShouldBeTrue();

        broker.Keys.ShouldBe(["BTC|binance"]);
        broker.Messages.ShouldBe([(MarketDataTopics.VenueTradedVolume.Name, new VenueTradedSecond("BTC", "binance", Now, 2.5, 59_990, 60_010, 60_001.5, 7))]);

        var meterFactory = new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>();
        using var measurements = new MeasurementsOf(meterFactory);
        var failure = new InvalidOperationException("can not start to connect nats server");
        var log = new RecordingLogger<MessagingVenueTradedVolumePublisher>();

        (await new MessagingVenueTradedVolumePublisher(new BrokerForTests(failure), new MarketDataMetrics(meterFactory), log)
            .PublishAsync(second, TestContext.Current.CancellationToken)).ShouldBeFalse();

        measurements.Recorded.Select(measurement => (measurement.Instrument, measurement.Topic)).ShouldBe([("market_data.publications_deferred", "market-data.venue-traded-volume")]);
        log.Entries.ShouldHaveSingleItem().ShouldBe((LogLevel.Warning, failure, "Broker unavailable: traded volume of BTC on binance not published, sent again with the next second"));
    }

    [Fact]
    public async Task A_feeder_shutting_down_stops_publishing_traded_volume_at_once()
    {
        using var shutdown = new CancellationTokenSource();
        await shutdown.CancelAsync();
        var broker = new BrokerForTests(new OperationCanceledException(shutdown.Token));

        await Should.ThrowAsync<OperationCanceledException>(async () =>
            await new MessagingVenueTradedVolumePublisher(broker, Metrics(), NullLogger<MessagingVenueTradedVolumePublisher>.Instance)
                .PublishAsync(new TradedSecond("BTC", "binance", Now, 1, 1, 1, 1, 1), shutdown.Token));
    }

    private sealed class MeasurementsOf : IDisposable
    {
        private readonly MeterListener listener = new();

        public MeasurementsOf(IMeterFactory meterFactory)
        {
            listener.InstrumentPublished = (instrument, subscribed) =>
            {
                if (ReferenceEquals(instrument.Meter.Scope, meterFactory))
                {
                    subscribed.EnableMeasurementEvents(instrument);
                }
            };
            listener.SetMeasurementEventCallback<long>((instrument, _, tags, _) => Record(instrument, tags));
            listener.SetMeasurementEventCallback<int>((instrument, _, tags, _) => Record(instrument, tags));
            listener.Start();
        }

        public ConcurrentQueue<(string Instrument, string? Topic)> Recorded { get; } = new();

        public void Dispose() => listener.Dispose();

        private void Record(Instrument instrument, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        {
            string? topic = null;
            foreach (var tag in tags)
            {
                if (tag.Key == "topic")
                {
                    topic = tag.Value as string;
                }
            }

            Recorded.Enqueue((instrument.Name, topic));
        }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, Exception? Exception, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, exception, formatter(state, exception)));
    }

    private sealed class BrokerForTests(Exception? failure) : IMessagePublisher
    {
        public List<string> Keys { get; } = [];

        public List<(string Topic, object? Message)> Messages { get; } = [];

        public List<(string Topic, IReadOnlyDictionary<string, string> Headers)> WithHeaders { get; } = [];

        public ValueTask PublishAsync<TMessage>(Topic topic, string key, TMessage message, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
        {
            WithHeaders.Add((topic.Name, headers));
            return PublishAsync(topic, key, message, cancellationToken);
        }

        public ValueTask PublishAsync<TMessage>(Topic topic, string key, TMessage message, CancellationToken cancellationToken)
        {
            if (failure is not null)
            {
                throw failure;
            }

            Keys.Add(key);
            Messages.Add((topic.Name, message));
            return ValueTask.CompletedTask;
        }

        public ValueTask PublishIdempotentlyAsync<TMessage>(Topic topic, string key, string messageId, TMessage message, CancellationToken cancellationToken) =>
            PublishAsync(topic, key, message, cancellationToken);
    }
}

using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Instruments.Contracts.Grpc;
using InternalServices;
using MarketHistory.Contracts.Grpc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pricing.Adapters.Replay;
using Pricing.Contracts;
using Pricing.Entities;
using Pricing.UseCases;
using PricingParameters.Contracts.Grpc;
using HistoryValues = MarketHistory.Contracts.Grpc.MarketHistoryGrpcValues;
using InstrumentAmount = Instruments.Contracts.Grpc.DecimalValue;
using InstrumentContract = Instruments.Contracts.Grpc.ListedOptionContract;

namespace Pricing.Adapters.Tests;

public sealed class RecordedChainReplayTests
{
    private static readonly DateTimeOffset Asked = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);

    private static readonly RecordedOptionSample Sample = new()
    {
        Venue = "deribit",
        VenueSymbol = "BTC-25DEC26-60000-C",
        Strike = HistoryValues.ToDecimalValue(60_000m),
        Right = "Call",
        BidPrice = HistoryValues.ToDecimalValue(3_000m),
        AskPrice = HistoryValues.ToDecimalValue(3_100.5m),
        MarkImpliedVolatility = 0.52,
        BidAmount = HistoryValues.ToDecimalValue(4m),
        SampledAt = Timestamp.FromDateTimeOffset(Asked),
        Forward = new RecordedForwardPrice { Price = HistoryValues.ToDecimalValue(60_900m), IndexPrice = HistoryValues.ToDecimalValue(60_000m), IsFuturesPrice = true },
    };

    private sealed class RecordedHistory : MarketHistoryService.MarketHistoryServiceClient
    {
        public List<string> UnderlyingsRead { get; } = [];

        public StreamOptionChainQuotesRequest? ChainRead { get; private set; }

        public override AsyncServerStreamingCall<StreamSpotTicksResponse> StreamSpotTicks(StreamSpotTicksRequest request, Metadata? headers = null, DateTime? deadline = null, CancellationToken cancellationToken = default)
        {
            UnderlyingsRead.Add(request.UnderlyingSymbol);
            var price = request.UnderlyingSymbol == StablecoinBasis.Token ? 1m : 60_000m;
            return Streamed(SecondsOf(request.From, request.Before).SelectMany(at => new[] { "coinbase", "kraken" }.Select(venue => new StreamSpotTicksResponse
            {
                Tick = new RecordedSpotTick { UnderlyingSymbol = request.UnderlyingSymbol, Venue = venue, Price = HistoryValues.ToDecimalValue(price), QuotedAt = Timestamp.FromDateTimeOffset(at) },
            })));
        }

        public override AsyncServerStreamingCall<StreamOptionChainQuotesResponse> StreamOptionChainQuotes(StreamOptionChainQuotesRequest request, Metadata? headers = null, DateTime? deadline = null, CancellationToken cancellationToken = default)
        {
            ChainRead = request;
            return Streamed(SecondsOf(request.From, request.Before).Select(at => new StreamOptionChainQuotesResponse { Sample = new RecordedOptionSample(Sample) { SampledAt = Timestamp.FromDateTimeOffset(at) } }));
        }

        private static IEnumerable<DateTimeOffset> SecondsOf(Timestamp from, Timestamp before) =>
            Enumerable.Range(0, (int)(before - from).ToTimeSpan().TotalSeconds).Select(second => from.ToDateTimeOffset().AddSeconds(second));

        private static AsyncServerStreamingCall<TResponse> Streamed<TResponse>(IEnumerable<TResponse> responses) =>
            new(new RecordedResponses<TResponse>([.. responses]), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
    }

    private sealed class HistoryOutOfReach : MarketHistoryService.MarketHistoryServiceClient
    {
        public override AsyncServerStreamingCall<StreamSpotTicksResponse> StreamSpotTicks(StreamSpotTicksRequest request, Metadata? headers = null, DateTime? deadline = null, CancellationToken cancellationToken = default) =>
            throw new RpcException(new Status(StatusCode.Unavailable, "The market history is out of reach."));
    }

    private sealed class RecordedResponses<TResponse>(IReadOnlyList<TResponse> responses) : IAsyncStreamReader<TResponse>
    {
        private int position = -1;

        public TResponse Current => responses[position];

        public Task<bool> MoveNext(CancellationToken cancellationToken) => Task.FromResult(++position < responses.Count);
    }

    private sealed class ChristmasListings : OptionChainCatalogService.OptionChainCatalogServiceClient
    {
        public override AsyncUnaryCall<GetListedOptionChainResponse> GetListedOptionChainAsync(GetListedOptionChainRequest request, Metadata? headers = null, DateTime? deadline = null, CancellationToken cancellationToken = default)
        {
            var contract = new InstrumentContract { OptionId = Guid.NewGuid().ToString(), Right = Instruments.Contracts.Grpc.OptionRight.Call, Strike = new InstrumentAmount { Units = 60_000 } };
            contract.VenueListings.Add(new VenueListing { Venue = "deribit", VenueSymbol = Sample.VenueSymbol, PremiumCurrency = "USDC", BaseTickSize = new InstrumentAmount { Units = 5 }, DelistedAt = Timestamp.FromDateTimeOffset(Asked.AddMonths(1)) });
            var response = new GetListedOptionChainResponse();
            response.Contracts.Add(contract);
            return Answered(response);
        }
    }

    private sealed class CalibratedParameters : UnderlyingPricingParametersService.UnderlyingPricingParametersServiceClient
    {
        public override AsyncUnaryCall<GetUnderlyingPricingParametersResponse> GetUnderlyingPricingParametersAsync(GetUnderlyingPricingParametersRequest request, Metadata? headers = null, DateTime? deadline = null, CancellationToken cancellationToken = default) =>
            Answered(new GetUnderlyingPricingParametersResponse { Parameters = new PricingParameters.Contracts.Grpc.UnderlyingPricingParameters { UnderlyingSymbol = request.UnderlyingSymbol, Volatility = 0.55, RiskFreeRate = 0.04, Version = 3 } });
    }

    private static AsyncUnaryCall<TResponse> Answered<TResponse>(TResponse response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });

    private static ServiceProvider ServicesReading(MarketHistoryService.MarketHistoryServiceClient history) =>
        new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Pricing:TimeDecayRevaluationInterval"] = "00:00:02" }).Build())
            .AddSingleton<TimeProvider>(TestClock.Current)
            .AddSingleton(new InternalServiceAddresses())
            .AddSingleton(history)
            .AddSingleton<OptionChainCatalogService.OptionChainCatalogServiceClient, ChristmasListings>()
            .AddSingleton<UnderlyingPricingParametersService.UnderlyingPricingParametersServiceClient, CalibratedParameters>()
            .AddRecordedChainReplay()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

    [Fact]
    public async Task A_recorded_period_is_valued_again_with_the_ticks_and_the_futures_of_that_time()
    {
        var history = new RecordedHistory();
        await using var services = ServicesReading(history);

        var updates = (await services.GetRequiredService<IRecordedChainReplay>().ReplayAsync("BTC", Christmas, Asked, Asked.AddSeconds(10), TestContext.Current.CancellationToken)).ShouldNotBeNull().ToList();

        updates.ShouldNotBeEmpty();
        updates.ShouldAllBe(update => update.ValuedAt >= Asked && update.ValuedAt < Asked.AddSeconds(10));
        history.UnderlyingsRead.ShouldBe(["BTC", StablecoinBasis.Token], ignoreOrder: true);
        history.ChainRead.ShouldNotBeNull().ExpiryDate.ShouldBe("2026-12-25");
        history.ChainRead.From.ToDateTimeOffset().ShouldBe(Asked.AddMinutes(-2));
        services.GetRequiredService<ReplayCadence>().TimeDecayRevaluation.ShouldBe(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task A_market_history_out_of_reach_is_told_as_missing_reference_data()
    {
        await using var services = ServicesReading(new HistoryOutOfReach());

        await Should.ThrowAsync<ReferenceDataUnavailableException>(() =>
            services.GetRequiredService<IRecordedChainReplay>().ReplayAsync("BTC", Christmas, Asked, Asked.AddSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_recorded_sample_is_replayed_as_the_quote_the_engine_received()
    {
        var quoted = GrpcRecordedChainMarkets.ToReplayedQuote(Sample);

        quoted.Venue.ShouldBe("deribit");
        quoted.Tick.Strike.ShouldBe(60_000);
        quoted.Tick.Right.ShouldBe(Entities.OptionRight.Call);
        quoted.Tick.Quote.BidPrice.ShouldBe(3_000);
        quoted.Tick.Quote.AskPrice.ShouldBe(3_100.5);
        quoted.Tick.Quote.BidAmount.ShouldBe(4);
        quoted.Tick.Quote.AskAmount.ShouldBe(double.NaN);
        quoted.Tick.Quote.BidVenue.ShouldBe(OptionMarketVenues.CodeOf("deribit"));
        quoted.Forward.ShouldBe(new VenueForwardQuote(60_900, 60_000, true, Asked));

        var bare = new RecordedOptionSample(Sample) { Right = "Put", AskPrice = null, Forward = null };
        bare.ClearMarkImpliedVolatility();
        var oneSided = GrpcRecordedChainMarkets.ToReplayedQuote(bare);
        oneSided.Tick.Right.ShouldBe(Entities.OptionRight.Put);
        oneSided.Tick.Quote.AskPrice.ShouldBe(double.NaN);
        oneSided.Tick.Quote.MarkImpliedVolatility.ShouldBe(double.NaN);
        oneSided.Forward.ShouldBeNull();
    }
}

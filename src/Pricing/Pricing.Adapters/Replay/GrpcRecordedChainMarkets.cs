using System.Globalization;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using MarketHistory.Contracts.Grpc;
using Pricing.Contracts;
using Pricing.Entities;
using Pricing.UseCases;

namespace Pricing.Adapters.Replay;

public sealed class GrpcRecordedChainMarkets(MarketHistoryService.MarketHistoryServiceClient history) : IRecordedChainMarkets
{
    public async Task<RecordedChainMarket> ReadAsync(OptionChainKey chainKey, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        try
        {
            var readingSpot = SpotAsync(chainKey.UnderlyingSymbol, from, before, cancellationToken);
            var readingStablecoin = SpotAsync(StablecoinBasis.Token, from, before, cancellationToken);
            var readingOptions = OptionsAsync(chainKey, from, before, cancellationToken);
            await Task.WhenAll(readingSpot, readingStablecoin, readingOptions);
            return new RecordedChainMarket(await readingSpot, await readingStablecoin, await readingOptions);
        }
        catch (RpcException unanswered)
        {
            throw new PricingReferenceDataUnavailableException($"Recorded market of {chainKey} unavailable: {unanswered.StatusCode} {unanswered.Status.Detail}", unanswered);
        }
    }

    public static ReplayedOptionQuote ToReplayedQuote(RecordedOptionSample sample)
    {
        var venue = OptionMarketVenues.CodeOf(sample.Venue);
        var sampledAt = sample.SampledAt.ToDateTimeOffset();
        return new ReplayedOptionQuote(
            sample.Venue,
            new VenueOptionTick(
                sample.VenueSymbol,
                (double)sample.Strike.ToDecimal(),
                sample.Right == nameof(OptionRight.Put) ? OptionRight.Put : OptionRight.Call,
                new OptionMarketQuote(
                    AmountOf(sample.BidPrice),
                    AmountOf(sample.AskPrice),
                    sample.HasMarkImpliedVolatility ? sample.MarkImpliedVolatility : double.NaN,
                    AmountOf(sample.BidAmount),
                    AmountOf(sample.AskAmount),
                    venue,
                    venue),
                sampledAt),
            sample.Forward is { } forward
                ? new VenueForwardQuote((double)forward.Price.ToDecimal(), (double)forward.IndexPrice.ToDecimal(), forward.IsFuturesPrice, sampledAt)
                : null);
    }

    private async Task<IReadOnlyList<VenueSpotQuote>> SpotAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        using var call = history.StreamSpotTicks(
            new StreamSpotTicksRequest { UnderlyingSymbol = underlyingSymbol, From = Timestamp.FromDateTimeOffset(from), Before = Timestamp.FromDateTimeOffset(before) },
            cancellationToken: cancellationToken);
        return await call.ResponseStream.ReadAllAsync(cancellationToken)
            .Select(response => new VenueSpotQuote(response.Tick.Venue, (double)response.Tick.Price.ToDecimal(), response.Tick.QuotedAt.ToDateTimeOffset()))
            .ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<ReplayedOptionQuote>> OptionsAsync(OptionChainKey chainKey, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        using var call = history.StreamOptionChainQuotes(
            new StreamOptionChainQuotesRequest
            {
                UnderlyingSymbol = chainKey.UnderlyingSymbol,
                ExpiryDate = chainKey.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                From = Timestamp.FromDateTimeOffset(from),
                Before = Timestamp.FromDateTimeOffset(before),
            },
            cancellationToken: cancellationToken);
        return await call.ResponseStream.ReadAllAsync(cancellationToken).Select(response => ToReplayedQuote(response.Sample)).ToListAsync(cancellationToken);
    }

    private static double AmountOf(DecimalValue? amount) => amount is null ? double.NaN : (double)amount.ToDecimal();
}

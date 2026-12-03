using System.Globalization;
using MarketData.Adapters.FeedSharing;
using MarketData.Contracts;
using MarketData.Entities;
using MarketData.UseCases;
using Messaging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Publishing;

public sealed partial class MessagingOptionChainQuotesPublisher(
    IMessagePublisher publisher,
    IOptions<MarketDataEdgeOptions> edgeOptions,
    MarketDataMetrics metrics,
    ILogger<MessagingOptionChainQuotesPublisher> logger) : IOptionChainQuotesPublisher
{
    public async ValueTask<bool> PublishAsync(OptionChainQuotes chainQuotes, CancellationToken cancellationToken)
    {
        try
        {
            var tick = new OptionChainQuotesTick(
                chainQuotes.UnderlyingSymbol,
                chainQuotes.ExpiryDate,
                chainQuotes.Venue,
                chainQuotes.QuotedAt,
                [.. chainQuotes.Quotes.Select(quote => new ListedOptionQuoteLine(
                    quote.VenueSymbol,
                    quote.Strike,
                    quote.Right.ToString(),
                    quote.BidPrice,
                    quote.AskPrice,
                    quote.MarkPrice,
                    quote.MarkImpliedVolatility,
                    quote.BidAmount,
                    quote.AskAmount,
                    quote.QuotedAt))],
                chainQuotes.Forward?.Price,
                chainQuotes.Forward?.IndexPrice,
                chainQuotes.Forward?.IsFuturesPrice ?? false);
            await PublishTickAsync(chainQuotes, tick, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            metrics.RecordPublicationDeferred(MarketDataTopics.OptionChainQuotes.Name);
            LogPublicationDeferred(exception, chainQuotes.ChainKey);
            return false;
        }

        metrics.RecordOptionChainQuotesPublication(chainQuotes.UnderlyingSymbol, chainQuotes.Venue, chainQuotes.Quotes.Count);
        return true;
    }

    public static string PartitionedChainKey(OptionChainQuotes chainQuotes) => string.Create(CultureInfo.InvariantCulture, $"{chainQuotes.UnderlyingSymbol}:{chainQuotes.ExpiryDate:yyyy-MM-dd}");

    private ValueTask PublishTickAsync(OptionChainQuotes chainQuotes, OptionChainQuotesTick tick, CancellationToken cancellationToken)
    {
        var edge = edgeOptions.Value;
        if (!edge.Enabled)
        {
            return publisher.PublishAsync(MarketDataTopics.OptionChainQuotes, chainQuotes.ChainKey, tick, cancellationToken);
        }

        var chain = PartitionedChainKey(chainQuotes);
        var newestQuote = chainQuotes.Quotes.Select(quote => quote.QuotedAt ?? chainQuotes.QuotedAt).DefaultIfEmpty(chainQuotes.QuotedAt).Max();
        var headers = new Dictionary<string, string>
        {
            [OptionChainQuotesHeaders.Venue] = chainQuotes.Venue,
            [OptionChainQuotesHeaders.Chain] = chain,
            [OptionChainQuotesHeaders.NewestQuote] = newestQuote.UtcTicks.ToString(CultureInfo.InvariantCulture),
        };
        return publisher.PublishAsync(MarketDataTopics.OptionChainQuotesOfPartition(ChainPartitions.PartitionOf(chain, edge.Partitions)), chainQuotes.ChainKey, tick, headers, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Broker unavailable: option chain quotes {ChainKey} not published, sent again once the chain changes or within the liveness interval")]
    private partial void LogPublicationDeferred(Exception exception, string chainKey);
}

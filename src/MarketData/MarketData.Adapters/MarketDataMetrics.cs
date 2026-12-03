using System.Diagnostics.Metrics;

namespace MarketData.Adapters;

public sealed class MarketDataMetrics
{
    public const string MeterName = "MarketData.Feeder";

    private readonly Counter<long> venueQuotes;
    private readonly Counter<long> venueQuotesUnavailable;
    private readonly Counter<long> venueSpotPublications;
    private readonly Counter<long> optionChainQuotesPublications;
    private readonly Histogram<int> optionChainQuotedOptions;
    private readonly Counter<long> publicationsDeferred;

    public MarketDataMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        venueQuotes = meter.CreateCounter<long>("market_data.venue.quotes", "{quote}", "Quotes received from a venue");
        venueQuotesUnavailable = meter.CreateCounter<long>("market_data.venue.quotes_unavailable", "{quote}", "Venue quote requests that failed");
        venueSpotPublications = meter.CreateCounter<long>("market_data.venue_spot.publications", "{tick}", "Venue spot ticks published after a change");
        optionChainQuotesPublications = meter.CreateCounter<long>("market_data.option_chain_quotes.publications", "{chain}", "Option chain quotes published after a change");
        optionChainQuotedOptions = meter.CreateHistogram<int>("market_data.option_chain_quotes.options", "{option}", "Options quoted in a published option chain");
        publicationsDeferred = meter.CreateCounter<long>("market_data.publications_deferred", "{publication}", "Publications the broker could not take, sent again once the market changes");
    }

    public void RecordOptionChainQuotesPublication(string underlyingSymbol, string venue, int quotedOptions)
    {
        KeyValuePair<string, object?>[] tags = [new("underlying", underlyingSymbol), new("venue", venue)];
        optionChainQuotesPublications.Add(1, tags);
        optionChainQuotedOptions.Record(quotedOptions, tags);
    }

    public void RecordVenueQuote(string venue, string underlyingSymbol) =>
        venueQuotes.Add(1, new KeyValuePair<string, object?>("venue", venue), new KeyValuePair<string, object?>("underlying", underlyingSymbol));

    public void RecordVenueQuoteUnavailable(string venue) => venueQuotesUnavailable.Add(1, new KeyValuePair<string, object?>("venue", venue));

    public void RecordPublicationDeferred(string topic) => publicationsDeferred.Add(1, new KeyValuePair<string, object?>("topic", topic));

    public void RecordVenueSpotPublication(string underlyingSymbol, string venue) =>
        venueSpotPublications.Add(1, new KeyValuePair<string, object?>("underlying", underlyingSymbol), new KeyValuePair<string, object?>("venue", venue));
}

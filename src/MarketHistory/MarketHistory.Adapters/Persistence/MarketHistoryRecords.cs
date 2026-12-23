namespace MarketHistory.Adapters.Persistence;

public sealed class SpotTickRecord
{
    public required string UnderlyingSymbol { get; init; }

    public required string Venue { get; init; }

    public required decimal Price { get; init; }

    public required DateTimeOffset QuotedAt { get; init; }
}

public sealed class OptionQuoteRecord
{
    public required string UnderlyingSymbol { get; init; }

    public required DateOnly ExpiryDate { get; init; }

    public required string Venue { get; init; }

    public required string VenueSymbol { get; init; }

    public required decimal Strike { get; init; }

    public required string Right { get; init; }

    public decimal? BidPrice { get; init; }

    public decimal? AskPrice { get; init; }

    public decimal? MarkPrice { get; init; }

    public double? MarkImpliedVolatility { get; init; }

    public required DateTimeOffset SampledAt { get; init; }

    public decimal? BidAmount { get; init; }

    public decimal? AskAmount { get; init; }

    public decimal? ForwardPrice { get; init; }

    public decimal? ForwardIndexPrice { get; init; }

    public bool? IsForwardFuturesPrice { get; init; }
}

public sealed class TradedSecondRecord
{
    public required string UnderlyingSymbol { get; init; }

    public required string Venue { get; init; }

    public required DateTimeOffset StartsAt { get; init; }

    public required decimal Volume { get; init; }

    public required decimal Low { get; init; }

    public required decimal High { get; init; }

    public required decimal VolumeWeightedPrice { get; init; }

    public required int TradeCount { get; init; }
}

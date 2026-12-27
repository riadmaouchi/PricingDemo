using System.ComponentModel;
using System.Globalization;
using Pricing.Contracts;
using Quoting.Contracts;

namespace TraderAgent.Adapters.Readings;

public sealed class DeskReadings(IGrainFactory grainFactory, TimeProvider timeProvider)
{
    private const int MostRequests = 100;

    private static readonly TimeSpan BlotterWait = TimeSpan.FromSeconds(10);

    [DisplayName("describe_spot")]
    [Description("Composite spot of an underlying now, its price a day before, and its samples every 15 minutes over the last 24 hours, oldest first.")]
    public async Task<SpotReading> DescribeSpotAsync([Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol)
    {
        var underlying = UnderlyingOf(underlyingSymbol);
        var spot = await underlying.DescribeCompositeSpotAsync();
        var history = await underlying.DescribeSpotHistoryAsync();
        return new SpotReading(
            SymbolOf(underlyingSymbol),
            spot?.Price,
            spot?.QuotedAt,
            history.PriceADayBefore,
            [.. history.SampledAt.Zip(history.Prices, (at, price) => new SpotSample(at, price))]);
    }

    [DisplayName("describe_venues")]
    [Description("Venue health of an underlying: the spot of each venue, whether it is fresh, and whether its option quotes are fresh.")]
    public async Task<IReadOnlyList<VenueReading>> DescribeVenuesAsync([Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol) =>
        [.. (await UnderlyingOf(underlyingSymbol).DescribeVenuesAsync()).Select(VenueReading.Of)];

    [DisplayName("describe_chain_inputs")]
    [Description("What every option of one expiry is valued with now: spot, forward, at-the-money volatility and where it comes from (market smile, calibrated parameters or forced by a trader), carry and where it comes from, and the version of the pricing parameters.")]
    public async Task<ChainInputsReading> DescribeChainInputsAsync(
        [Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol,
        [Description("Expiry date formatted yyyy-MM-dd.")] string expiryDate)
    {
        var expiry = ExpiryOf(expiryDate);
        var inputs = await grainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(SymbolOf(underlyingSymbol), expiry)).DescribePricingInputsAsync();
        return inputs is null
            ? throw new ReadingUnavailableException($"The {SymbolOf(underlyingSymbol)} chain of {expiryDate} is not valued yet, or is not listed.")
            : ChainInputsReading.Of(SymbolOf(underlyingSymbol), expiry, inputs);
    }

    [DisplayName("describe_desk_marks")]
    [Description("The desk marks of one expiry: how far the volatility of the desk is from the market smile, at the money and in skew, in volatility points, and their latest changes with their time, author and reason, newest first. Both at 0 means the desk follows the market.")]
    public async Task<DeskMarksReading> DescribeDeskMarksAsync(
        [Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol,
        [Description("Expiry date formatted yyyy-MM-dd.")] string expiryDate) =>
        DeskMarksReading.Of(SymbolOf(underlyingSymbol), await grainFactory.GetGrain<IDeskVolatilityMarksGrain>(SymbolOf(underlyingSymbol)).DescribeAsync(ExpiryOf(expiryDate)));

    public Task<HeldDeskMarks[]> DescribeHeldMarksAsync(string underlyingSymbol) =>
        grainFactory.GetGrain<IDeskVolatilityMarksGrain>(SymbolOf(underlyingSymbol)).DescribeHeldAsync();

    public Task<ChainOpportunitiesReading> DescribeOpportunitiesAsync(string underlyingSymbol, DateOnly expiryDate, double edgeThresholdInTicks) =>
        grainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(SymbolOf(underlyingSymbol), expiryDate)).DescribeOpportunitiesAsync(edgeThresholdInTicks);

    [DisplayName("describe_requests")]
    [Description("The requests for stream on the desk blotter, open ones first: identifier, option or strategy, quantity, status, and the bid and ask the client sees. At most 100.")]
    public async Task<IReadOnlyList<RequestLine>> DescribeRequestsAsync(CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(BlotterWait, timeProvider);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var requests = await grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).WatchAsync(wait.Token).FirstOrDefaultAsync(wait.Token) ?? [];
            return [.. requests.OrderBy(view => view.Status is "Streaming" or "Pulled" ? 0 : 1).ThenByDescending(view => view.ExpiresAt).Take(MostRequests).Select(RequestLine.Of)];
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ReadingUnavailableException("The blotter did not answer in time.");
        }
    }

    [DisplayName("describe_request_pricing")]
    [Description("How one request for stream is priced: its theoretical value, spread, skew, size adjustment and volatility shift, the screen market, the pricing trace of each leg (fair value, volatility, forward, spot, versions and sources), and its latest decisions with their time and author, oldest first.")]
    public async Task<RequestPricingReading> DescribeRequestPricingAsync([Description("Identifier of the request, as describe_requests gives it.")] string requestId)
    {
        if (!Guid.TryParse(requestId, out var id))
        {
            throw new ReadingUnavailableException("The request identifier must be the one describe_requests gives.");
        }

        try
        {
            return RequestPricingReading.Of(await grainFactory.GetGrain<IQuoteStreamGrain>(id).DescribeAsync());
        }
        catch (QuoteStreamUnavailableException)
        {
            throw new ReadingUnavailableException($"The desk holds no request {id}.");
        }
    }

    [DisplayName("describe_desk")]
    [Description("Whether the desk is halted, by whom and why, and the net dollar delta per underlying and net vega per volatility point it holds, with their limits.")]
    public async Task<DeskReading> DescribeDeskAsync()
    {
        var status = await grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeDeskAsync();
        return new DeskReading(
            status.IsHalted,
            status.HaltedAt,
            status.HaltedBy,
            status.Reason,
            status.Exposure ?? [],
            status.MaximumNetDollarDeltaPerUnderlying,
            status.NetVegaPerVolatilityPoint,
            status.MaximumNetVegaPerVolatilityPoint);
    }

    private IUnderlyingGrain UnderlyingOf(string underlyingSymbol) => grainFactory.GetGrain<IUnderlyingGrain>(SymbolOf(underlyingSymbol));

    internal static string SymbolOf(string underlyingSymbol) => underlyingSymbol.Trim().ToUpperInvariant();

    internal static DateOnly ExpiryOf(string expiryDate) =>
        DateOnly.TryParseExact(expiryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiry)
            ? expiry
            : throw new ReadingUnavailableException("The expiry date must be formatted as yyyy-MM-dd.");
}

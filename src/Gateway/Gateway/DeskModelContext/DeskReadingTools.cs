using System.ComponentModel;
using System.Globalization;
using Gateway.OptionChainStreaming;
using ModelContextProtocol.Server;
using Pricing.Contracts;
using Quoting.Contracts;

namespace Gateway.DeskModelContext;

public sealed record StrikeLine(double Strike, IReadOnlyDictionary<string, double> Call, IReadOnlyDictionary<string, double> Put);

public sealed record OptionChainReading(
    string UnderlyingSymbol,
    string ExpiryDate,
    DateTimeOffset ValuedAt,
    double SpotPrice,
    bool IsSpotStale,
    double Forward,
    double ModelVolatility,
    int ListedOptions,
    IReadOnlyList<StrikeLine> StrikesAroundTheForward);

public sealed record DeskQuotingReading(
    bool IsHalted,
    string? HaltedBy,
    string? HaltReason,
    int StreamingRequests,
    int PulledRequests,
    int SettledRequests,
    IReadOnlyList<DeskUnderlyingExposure> Exposure,
    decimal NetVegaPerVolatilityPoint);

public sealed record HedgeOrderReading(
    Guid OrderId,
    string UnderlyingSymbol,
    string Side,
    decimal Units,
    string Strategy,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    decimal? LimitPrice,
    string State,
    decimal Filled,
    decimal? AveragePrice,
    decimal? ArrivalPrice,
    decimal? TimeWeightedPrice,
    string BenchmarkSource,
    IReadOnlyList<string> AllowedActions);

[McpServerToolType]
public sealed class DeskReadingTools(OptionChainFeeds feeds, IUnderlyingVenues venues, IGrainFactory grainFactory, TimeProvider timeProvider)
{
    private const double StrikeTolerance = 1e-9;

    private static readonly TimeSpan BoardWait = TimeSpan.FromSeconds(10);

    [McpServerTool(Name = "describe_venues", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Venue health of an underlying: spot of each venue, whether it contributes to the composite spot, and whether its option quotes are fresh.")]
    public async Task<VenueHealthLine[]> DescribeVenuesAsync([Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol) =>
        await venues.DescribeAsync(underlyingSymbol.ToUpperInvariant());

    [McpServerTool(Name = "describe_option_chain", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Latest theoretical values, greeks, market quotes and implied volatilities of the listed options of one expiry, for the strikes closest to the forward.")]
    public async Task<OptionChainReading> DescribeOptionChainAsync(
        [Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol,
        [Description("Expiry date formatted yyyy-MM-dd.")] string expiryDate,
        [Description("How many strikes around the forward to return, between 1 and 40.")] int strikes = 10,
        CancellationToken cancellationToken = default)
    {
        var expiry = ExpiryOf(expiryDate);
        using var timeout = new CancellationTokenSource(BoardWait, timeProvider);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var board = await feeds.SubscribeAsync(OptionChainGrainKey.For(underlyingSymbol.ToUpperInvariant(), expiry), wait.Token).FirstOrDefaultAsync(wait.Token)
            ?? throw new InvalidOperationException($"No theoretical values for {underlyingSymbol} {expiryDate}.");
        return ReadingOf(board, Math.Clamp(strikes, 1, 40));
    }

    [McpServerTool(Name = "describe_volatility_surface", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("The arbitrage-free eSSVI volatility surface of an underlying, calibrated in shadow next to the per-expiry smiles that value the options: its slices, and how each model fits the market (error, distance outside the bid-ask spread, share of options within it, static arbitrages), with the calendar arbitrages between smiles and those executable in the quotes.")]
    public async Task<VolatilitySurfaceReading> DescribeVolatilitySurfaceAsync([Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol) =>
        await grainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol.ToUpperInvariant()).DescribeVolatilitySurfaceAsync()
        ?? throw new InvalidOperationException($"No volatility surface for {underlyingSymbol} yet: it needs smiles of at least two expiries.");

    [McpServerTool(Name = "describe_forward_curve", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Forward curve of an underlying implied by the futures and forwards the venues quote with their options: for each expiry the annual carry ln(forward / index) / years (median across venues), the forward on the composite spot, and how many venues and real futures contribute.")]
    public async Task<ForwardCurvePoint[]> DescribeForwardCurveAsync([Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol)
    {
        var curve = await grainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol.ToUpperInvariant()).DescribeForwardCurveAsync();
        return curve.Length > 0 ? curve : throw new InvalidOperationException($"No venue quotes a forward for {underlyingSymbol} yet.");
    }

    [McpServerTool(Name = "surface_volatility_at", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Volatilities read on the shadow eSSVI surface of an underlying for any expiry date, listed or not, at strikes given as a ratio to the forward of that expiry (1 is at the money). Never used to value or quote.")]
    public async Task<SurfaceVolatilityPoint[]> SurfaceVolatilityAtAsync(
        [Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol,
        [Description("Expiry date formatted yyyy-MM-dd, listed or not.")] string expiryDate,
        [Description("Strikes as a ratio to the forward, for example 0.9, 1, 1.1; at most 200.")] double[] strikesOverForward)
    {
        var points = await grainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol.ToUpperInvariant()).VolatilitiesOnTheSurfaceAsync(ExpiryOf(expiryDate), strikesOverForward);
        return points.Length > 0 ? points : throw new InvalidOperationException($"No volatility surface for {underlyingSymbol} on {expiryDate}.");
    }

    [McpServerTool(Name = "value_unlisted_option", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Theoretical value and greeks of an option no venue lists, valued on the eSSVI surface between the first and last listed expiries at the futures carry interpolated in time, only while the surface keeps 80 % of the quoted options within their bid-ask spread. A refusal names why: NoSurface, NoSpot, InvalidTerms, BeyondTheListedExpiries, SurfaceOutsideTheSpreads. Desk information, never a client price.")]
    public Task<UnlistedOptionReading> ValueUnlistedOptionAsync(
        [Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol,
        [Description("Expiry date formatted yyyy-MM-dd, listed or not.")] string expiryDate,
        [Description("Strike in the quote currency of the underlying.")] double strike,
        [Description("Call or Put.")] string right) =>
        grainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol.ToUpperInvariant()).ValueUnlistedOptionAsync(ExpiryOf(expiryDate), strike, RightOf(right));

    private static OptionRightCode RightOf(string right) =>
        Enum.TryParse<OptionRightCode>(right, ignoreCase: true, out var code) && Enum.IsDefined(code)
            ? code
            : throw new ArgumentException("Right must be Call or Put.", nameof(right));

    [McpServerTool(Name = "backtest_hedge", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Replays a hedge worked over time (TWAP, VWAP or POV) on the recorded spot and traded volume of an underlying, with the very rules of the live hedge order, and says what it would have filled, its average price, and its slippage in basis points against the arrival price and the time and volume weighted prices of the period. Reads the market history only; nothing is traded.")]
    public Task<HedgeBacktestView> BacktestHedgeAsync(
        [Description("Underlying symbol, for example BTC or ETH.")] string underlying,
        [Description("Buy or Sell.")] string side,
        [Description("Units of the underlying to hedge, for example 2.5.")] decimal units,
        [Description("Twap, Vwap (sliced along the volume recorded at the same hours of the five days before, as a Twap when none was recorded) or Pov.")] string strategy,
        [Description("Start of the period, ISO 8601 with its offset, for example 2026-12-22T09:00:00Z.")] string startsAt,
        [Description("End of the period, at most 31 days after its start.")] string endsAt,
        [Description("Seconds between two slices, at least 1.")] int sliceSeconds = 60,
        [Description("Limit price: no fill above it when buying, below it when selling.")] decimal? limitPrice = null,
        [Description("With Pov, the share of the traded volume to take, above 0 and at most 0.5: 0.1 is 10 percent.")] decimal participationRate = 0m) =>
        grainFactory.GetGrain<IHedgeBacktestGrain>(0).RunAsync(new HedgeBacktestTerms(
            underlying,
            side,
            units,
            strategy,
            InstantOf(startsAt, nameof(startsAt)),
            InstantOf(endsAt, nameof(endsAt)),
            limitPrice,
            TimeSpan.FromSeconds(sliceSeconds),
            participationRate));

    private static DateTimeOffset InstantOf(string text, string name) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant)
            ? instant
            : throw new ArgumentException($"{name} must be an ISO 8601 instant.", name);

    [McpServerTool(Name = "describe_desk_quoting", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Whether the desk is halted, by whom and why, how many requests for stream are streaming, pulled or settled, and the net dollar delta and vega per volatility point the desk holds per underlying from the trades it booked.")]
    public async Task<DeskQuotingReading> DescribeDeskQuotingAsync(CancellationToken cancellationToken = default)
    {
        var desk = grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var status = await desk.DescribeDeskAsync();
        using var timeout = new CancellationTokenSource(BoardWait, timeProvider);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        IReadOnlyList<QuoteStreamView> requests = await desk.WatchAsync(wait.Token).FirstOrDefaultAsync(wait.Token) ?? [];

        return new DeskQuotingReading(
            status.IsHalted,
            status.HaltedBy,
            status.Reason,
            requests.Count(view => view.Status == "Streaming"),
            requests.Count(view => view.Status == "Pulled"),
            requests.Count(view => view.Status is not ("Streaming" or "Pulled")),
            status.Exposure ?? [],
            status.NetVegaPerVolatilityPoint);
    }

    [McpServerTool(Name = "describe_hedge_orders", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("The latest hedges the desk works over time (TWAP or VWAP), newest first: underlying, side, units, algorithm, period, limit price, state, units filled, average price, arrival price, the time-weighted price of the period and where it was read, and what a trader may do with each now.")]
    public async Task<IReadOnlyList<HedgeOrderReading>> DescribeHedgeOrdersAsync()
    {
        var orderIds = await grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeHedgeOrdersAsync();
        var views = await Task.WhenAll(orderIds.Select(orderId => grainFactory.GetGrain<IHedgeOrderGrain>(orderId).DescribeAsync()));
        return
        [
            .. views
                .Where(view => view.Terms is not null)
                .Select(view => new HedgeOrderReading(
                    view.OrderId,
                    view.Terms!.UnderlyingSymbol,
                    view.Terms.Side,
                    view.Terms.Units,
                    view.Terms.Strategy,
                    view.Terms.StartsAt,
                    view.Terms.EndsAt,
                    view.Terms.LimitPrice,
                    view.State,
                    view.Filled,
                    view.AveragePrice,
                    view.ArrivalPrice,
                    view.TimeWeightedPrice,
                    view.BenchmarkSource,
                    view.Actions ?? [])),
        ];
    }

    private static DateOnly ExpiryOf(string expiryDate) =>
        DateOnly.TryParseExact(expiryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiry)
            ? expiry
            : throw new ArgumentException("Expiry date must be formatted as yyyy-MM-dd.", nameof(expiryDate));

    public static OptionChainReading ReadingOf(OptionChainBoard board, int strikeCount)
    {
        var composition = board.Composition;
        var nearest = composition.Strikes.Distinct().OrderBy(strike => Math.Abs(strike - board.Forward)).Take(strikeCount).Order().ToArray();
        var lines = nearest.Select(strike => new StrikeLine(strike, MeasuresOf(board, strike, isCall: true), MeasuresOf(board, strike, isCall: false))).ToArray();
        return new OptionChainReading(
            board.UnderlyingSymbol,
            board.ExpiryDate,
            DateTimeOffset.FromUnixTimeMilliseconds(board.ValuedAtUnixMilliseconds),
            board.SpotPrice,
            board.IsSpotStale,
            board.Forward,
            board.ModelVolatility,
            composition.OptionIds.Length,
            lines);
    }

    private static Dictionary<string, double> MeasuresOf(OptionChainBoard board, double strike, bool isCall)
    {
        var composition = board.Composition;
        for (var option = 0; option < composition.OptionIds.Length; option++)
        {
            if (Math.Abs(composition.Strikes[option] - strike) <= StrikeTolerance * Math.Max(1, Math.Abs(strike)) && composition.IsCall[option] == isCall)
            {
                return TraderBoardMeasures.Names
                    .Select((name, measure) => (name, value: board.Measures[measure][option]))
                    .Where(entry => double.IsFinite(entry.value))
                    .ToDictionary(entry => entry.name, entry => entry.value);
            }
        }

        return [];
    }
}

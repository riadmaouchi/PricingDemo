using MarketData.Entities;
using Pricing.Entities;
using Pricing.UseCases;
using Quoting.Entities;
using Quoting.UseCases;
using QuantLib = QLNet.Utils;
using QuantLibRight = QLNet.Option.Type;

namespace Quoting.Backtests.Scenarios.Tests;

public sealed class ReferenceMarket : IPastOptionChainCatalog, IUnderlyingPricingParametersCatalog, IRecordedChainMarkets, IRecordedMarket, IRecordedRequests
{
    public const string Bitcoin = "BTC";
    public const string GoldClient = "client-1";

    private const double Tick = 5;
    private const double Rate = 0.04;
    private const int LargestRequest = 20;
    private const ulong Seed = 20261221;

    public static readonly DateTimeOffset Open = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset Close = Open.AddMinutes(10);
    public static readonly DateOnly Expiry = new(2027, 1, 29);

    private static readonly DateTimeOffset FirstSecond = Open.AddMinutes(-5);
    private static readonly DateTimeOffset LastSecond = Close.AddMinutes(5);
    private static readonly DateTimeOffset Shock = Open.AddSeconds(251);
    private static readonly DateTimeOffset SpreadsNarrowAgain = Shock.AddSeconds(90);
    private static readonly DateTimeOffset Silence = Open.AddMinutes(7);
    private static readonly DateTimeOffset MarketIsBack = Silence.AddSeconds(30);
    private static readonly string[] SpotVenues = ["coinbase", "kraken", "bitstamp"];
    private static readonly string[] OptionVenues = ["deribit", "okx"];

    private readonly double[] spotBySecond = SpotEachSecond();

    private readonly OptionChain chain = new(
        new OptionChainKey(Bitcoin, Expiry),
        [
            .. Enumerable.Range(0, 11).SelectMany(step => new[]
            {
                new ListedOption(OptionIdOf(step, OptionRight.Call), OptionRight.Call, StrikeOf(step), new PremiumTickSchedule(Tick, [], IsQuotedInUnderlying: false)),
                new ListedOption(OptionIdOf(step, OptionRight.Put), OptionRight.Put, StrikeOf(step), new PremiumTickSchedule(Tick, [], IsQuotedInUnderlying: false)),
            }),
        ],
        OptionChain.DefaultExpiryCutoff);

    public Task<OptionChain?> FindChainListedAtAsync(OptionChainKey chainKey, DateTimeOffset listedAt, CancellationToken cancellationToken) =>
        Task.FromResult(chainKey == chain.Key ? chain : null);

    public Task<UnderlyingPricingParameters?> FindCurrentAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        Task.FromResult<UnderlyingPricingParameters?>(new UnderlyingPricingParameters(0.55, Rate, 0, Version: 1));

    public Task<RecordedChainMarket> ReadAsync(OptionChainKey chainKey, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        DateTimeOffset[] quoted = [.. SecondsBetween(from, before).Where(IsQuoting)];
        return Task.FromResult(new RecordedChainMarket(
            [.. quoted.SelectMany(at => SpotVenues.Select((venue, rank) => new VenueSpotQuote(venue, SpotAt(at) + rank, at)))],
            [.. quoted.SelectMany(at => SpotVenues.Select(venue => new VenueSpotQuote(venue, 1, at)))],
            [.. quoted.SelectMany(at => OptionVenues.SelectMany((venue, rank) => QuotesOf(venue, rank, at)))]));
    }

    public Task<IReadOnlyList<MarketSample>?> SpotSamplesAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MarketSample>?>([.. SecondsBetween(from, before).Where(IsQuoting).Select(at => new MarketSample(at, (decimal)SpotAt(at), 0m))]);

    public Task<IReadOnlyList<MarketSample>?> TradedSecondsAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MarketSample>?>([.. SecondsBetween(from, before).Where(IsQuoting).Select(at => new MarketSample(at, (decimal)SpotAt(at), VolumeAt(at)))]);

    public Task<VolumeProfile?> VolumeProfileAsync(string underlyingSymbol, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken) =>
        Task.FromResult<VolumeProfile?>(new VolumeProfile([0.35m, 0.65m]));

    public Task<IReadOnlyList<RecordedRequest>?> SettledBetweenAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RecordedRequest>?>([.. Enumerable.Range(0, 60).Select(RequestOf)]);

    private static RecordedRequest RequestOf(int number, double[] spotBySecond)
    {
        var requestedAt = Open.AddSeconds((number * 10) + 1.75);
        var right = number % 2 == 0 ? OptionRight.Call : OptionRight.Put;
        var step = 3 + (number % 5);
        var side = number % 3 == 2 ? ClientSide.Sell : ClientSide.Buy;
        var isSpread = number % 6 == 5;
        var worth = FairAt(step, right, requestedAt, spotBySecond) - (isSpread ? FairAt(step + 2, right, requestedAt, spotBySecond) : 0);
        var strategy = isSpread
            ? QuotedStrategy.Of("Vertical", [new StrategyLeg(QuotedOptionOf(step, right), 1, ClientSide.Buy), new StrategyLeg(QuotedOptionOf(step + 2, right), 1, ClientSide.Sell)])
            : QuotedStrategy.OfOneOption(QuotedOptionOf(step, right));
        var patience = (number % 7) * Tick;
        var accepted = Math.Round((worth + (side == ClientSide.Buy ? patience : -patience)) / Tick) * Tick;
        return new RecordedRequest(new Guid(number, 1, 1, new byte[8]), $"client-{number % 4}", strategy, number == LargestRequest ? 400m : 1 + (number % 9), requestedAt, new RecordedTrade(side, (decimal)accepted));
    }

    private RecordedRequest RequestOf(int number) => RequestOf(number, spotBySecond);

    private IEnumerable<ReplayedOptionQuote> QuotesOf(string venue, int rank, DateTimeOffset at)
    {
        var forward = new VenueForwardQuote(ForwardAt(at, spotBySecond), SpotAt(at), IsFuturesPrice: true, at);
        foreach (var step in Enumerable.Range(0, 11))
        {
            foreach (var right in (OptionRight[])[OptionRight.Call, OptionRight.Put])
            {
                var fair = FairAt(step, right, at, spotBySecond);
                var halfSpread = Tick * (2 + rank) * (at >= Shock && at < SpreadsNarrowAgain ? 3 : 1);
                var quote = new OptionMarketQuote(
                    Math.Max(Tick, Math.Floor((fair - halfSpread) / Tick) * Tick),
                    Math.Ceiling((fair + halfSpread) / Tick) * Tick,
                    VolatilityAt(step, at),
                    BidAmount: 10,
                    AskAmount: 10);
                yield return new ReplayedOptionQuote(venue, new VenueOptionTick($"{venue}-{step}-{right}", StrikeOf(step), right, quote, at), forward);
            }
        }
    }

    public decimal SpotOf(DateTimeOffset at) => (decimal)SpotAt(at);

    public double FairOf(int step, OptionRight right, DateTimeOffset at) => FairAt(step, right, at, spotBySecond);

    public double DeltaOf(int step, OptionRight right, DateTimeOffset at) =>
        (FairAt(step, right, at, spotBySecond, spotFactor: 1.0001) - FairAt(step, right, at, spotBySecond, spotFactor: 0.9999)) / (0.0002 * SpotAt(at));

    public double[] ChangesOf(int step, OptionRight right, DateTimeOffset at, StressGrid grid) =>
        [.. grid.ListMoves().Select(move => FairAt(step, right, at, spotBySecond, 1 + (move.SpotMoveInPercent / 100), move.VolatilityMoveInPoints / 100) - FairOf(step, right, at))];

    private static double FairAt(int step, OptionRight right, DateTimeOffset at, double[] spotBySecond, double spotFactor = 1, double volatilityShift = 0)
    {
        var years = YearsToExpiry(at);
        return QuantLib.blackFormula(
            right == OptionRight.Call ? QuantLibRight.Call : QuantLibRight.Put,
            StrikeOf(step),
            ForwardAt(at, spotBySecond) * spotFactor,
            Math.Max(0.01, VolatilityAt(step, at) + volatilityShift) * Math.Sqrt(years),
            Math.Exp(-Rate * years));
    }

    private static double VolatilityAt(int step, DateTimeOffset at)
    {
        var moneyness = Math.Log(StrikeOf(step) / 60_000);
        return (at < Shock ? 0.50 : 0.58) - (0.15 * moneyness) + (0.9 * moneyness * moneyness);
    }

    private static double ForwardAt(DateTimeOffset at, double[] spotBySecond) => spotBySecond[SecondOf(at)] * Math.Exp(0.06 * YearsToExpiry(at));

    private static double YearsToExpiry(DateTimeOffset at) => (new DateTimeOffset(Expiry, OptionChain.DefaultExpiryCutoff, TimeSpan.Zero) - at).TotalDays / 365;

    private double SpotAt(DateTimeOffset at) => spotBySecond[SecondOf(at)];

    private static decimal VolumeAt(DateTimeOffset at) =>
        decimal.Round((decimal)(0.1 + (0.2 * SeededUniformSequence.UniformAt(Seed + 1, (ulong)SecondOf(at)))) * (at >= Shock && at < SpreadsNarrowAgain ? 4 : 1), 4);

    private static bool IsQuoting(DateTimeOffset at) => at < Silence || at >= MarketIsBack;

    private static double[] SpotEachSecond()
    {
        var moves = new SeededUniformSequence(Seed);
        var spot = 60_000.0;
        return
        [
            .. SecondsBetween(FirstSecond, LastSecond).Select(at =>
            {
                spot = Math.Round(spot * (1 + (0.0002 * (moves.Next() - 0.5)) - (at >= Shock && at < Shock.AddSeconds(3) ? 0.005 : 0)), 1);
                return spot;
            }),
        ];
    }

    private static IEnumerable<DateTimeOffset> SecondsBetween(DateTimeOffset from, DateTimeOffset before)
    {
        for (var at = FirstSecond; at < before && at < LastSecond; at = at.AddSeconds(1))
        {
            if (at >= from)
            {
                yield return at;
            }
        }
    }

    private static int SecondOf(DateTimeOffset at) => (int)(at - FirstSecond).TotalSeconds;

    private static double StrikeOf(int step) => 50_000 + (step * 2_000);

    private static Guid OptionIdOf(int step, OptionRight right) => new(step, (short)right, 7, new byte[8]);

    private static QuotedOption QuotedOptionOf(int step, OptionRight right) =>
        new(OptionIdOf(step, right), Bitcoin, Expiry, (decimal)StrikeOf(step), right == OptionRight.Call ? QuotedRight.Call : QuotedRight.Put);
}

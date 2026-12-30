using System.Globalization;
using Gateway.OptionChainStreaming;
using Microsoft.AspNetCore.SignalR;
using Pricing.Contracts;

namespace Gateway.PricingSheets;

public sealed record PricingSheetRowMessage(string UnderlyingSymbol, string ExpiryDate, double Strike, string Right, double? Volatility = null);

public sealed record PricingSheetValueMessage(
    string Source,
    string? Refusal,
    double TheoreticalValue,
    double DeskFairValue,
    double Delta,
    double Gamma,
    double Vega,
    double Theta,
    double BidPrice,
    double AskPrice,
    double ModelVolatility,
    double Forward,
    double DeskVolatility)
{
    public const string Listed = "Listed";
    public const string Unlisted = "Unlisted";
    public const string Unavailable = "Unavailable";

    public static PricingSheetValueMessage Refused(string refusal) =>
        new(Unavailable, refusal, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);
}

public sealed class PricingSheetValuation(OptionChainFeeds feeds, IGrainFactory grainFactory, TimeProvider timeProvider)
{
    public const int MostRowsPerCall = 500;
    public const int MostChainsPerCall = 20;
    public const double LowestTypedVolatility = 0.01;
    public const double HighestTypedVolatility = 5;
    private const double StrikeTolerance = 1e-9;
    private static readonly TimeSpan BoardWait = TimeSpan.FromSeconds(3);

    public async Task<PricingSheetValueMessage[]> ValueAsync(IReadOnlyList<PricingSheetRowMessage> rows, CancellationToken cancellationToken)
    {
        if (rows.Count > MostRowsPerCall)
        {
            throw new HubException($"A pricing sheet holds at most {MostRowsPerCall} rows.");
        }

        var chains = rows.Select(ChainOf).OfType<(string Underlying, DateOnly Expiry)>().Distinct().ToArray();
        if (chains.Length > MostChainsPerCall)
        {
            throw new HubException($"A pricing sheet spans at most {MostChainsPerCall} chains.");
        }

        var latestBoards = await Task.WhenAll(chains.Select(chain => LatestBoardAsync(chain.Underlying, chain.Expiry, cancellationToken)));
        var boards = chains.Zip(latestBoards).ToDictionary(chain => chain.First, chain => chain.Second);

        var typed = await ListedRowsAtTheirVolatilityAsync(rows, boards);
        var values = new PricingSheetValueMessage[rows.Count];
        for (var index = 0; index < rows.Count; index++)
        {
            values[index] = await ValueOfAsync(rows[index], boards, typed.GetValueOrDefault(index));
        }

        return values;
    }

    private static (string Underlying, DateOnly Expiry)? ChainOf(PricingSheetRowMessage row) =>
        !string.IsNullOrWhiteSpace(row.UnderlyingSymbol)
        && DateOnly.TryParseExact(row.ExpiryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiry)
            ? (row.UnderlyingSymbol.Trim().ToUpperInvariant(), expiry)
            : null;

    private async Task<OptionChainBoard?> LatestBoardAsync(string underlying, DateOnly expiry, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(BoardWait, timeProvider);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            return await feeds.SubscribeAsync(OptionChainGrainKey.For(underlying, expiry), wait.Token).FirstOrDefaultAsync(wait.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private async Task<Dictionary<int, OptionValuationReading?>> ListedRowsAtTheirVolatilityAsync(
        IReadOnlyList<PricingSheetRowMessage> rows,
        Dictionary<(string Underlying, DateOnly Expiry), OptionChainBoard?> boards)
    {
        var rowsByChain = rows
            .Select((row, index) => (row, index, chain: AreValidTerms(row) ? ChainOf(row) : null))
            .Where(line => line.chain is not null && HasUsableVolatility(line.row))
            .Select(line => (line.index, chain: line.chain!.Value, option: ListedOptionOf(boards[line.chain!.Value], line.row)))
            .Where(line => line.option is not null)
            .GroupBy(line => line.chain);

        var valued = await Task.WhenAll(rowsByChain.Select(async lines =>
        {
            var options = lines.Select(line => new OptionAtVolatility(line.option!.Value, rows[line.index].Volatility!.Value)).ToArray();
            var readings = await grainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(lines.Key.Underlying, lines.Key.Expiry)).ValueAtVolatilitiesAsync(options);
            return lines.Select(line => line.index).Zip(readings);
        }));
        return valued.SelectMany(lines => lines).ToDictionary(line => line.First, line => line.Second);
    }

    private static Guid? ListedOptionOf(OptionChainBoard? board, PricingSheetRowMessage row) =>
        board is not null && ListedIndexOf(board, row.Strike, row.Right == "Call") is { } option ? Guid.Parse(board.Composition.OptionIds[option]) : null;

    private static bool AreValidTerms(PricingSheetRowMessage row) => row.Right is "Call" or "Put" && row.Strike > 0 && double.IsFinite(row.Strike);

    private static bool HasUsableVolatility(PricingSheetRowMessage row) => row.Volatility is >= LowestTypedVolatility and <= HighestTypedVolatility;

    private async Task<PricingSheetValueMessage> ValueOfAsync(
        PricingSheetRowMessage row,
        Dictionary<(string, DateOnly), OptionChainBoard?> boards,
        OptionValuationReading? atItsVolatility)
    {
        if (ChainOf(row) is not { } chain || !AreValidTerms(row))
        {
            return PricingSheetValueMessage.Refused("InvalidTerms");
        }

        if (row.Volatility is not null && !HasUsableVolatility(row))
        {
            return PricingSheetValueMessage.Refused("InvalidVolatility");
        }

        if (boards[chain] is { } board && ListedIndexOf(board, row.Strike, row.Right == "Call") is { } option)
        {
            return ListedValueOf(board, option, row.Volatility, atItsVolatility);
        }

        var right = row.Right == "Call" ? OptionRightCode.Call : OptionRightCode.Put;
        var underlying = grainFactory.GetGrain<IUnderlyingGrain>(chain.Underlying);
        var reading = row.Volatility is { } volatility
            ? await underlying.ValueUnlistedOptionAtVolatilityAsync(chain.Expiry, row.Strike, right, volatility)
            : await underlying.ValueUnlistedOptionAsync(chain.Expiry, row.Strike, right);
        return UnlistedValueOf(reading);
    }

    private static PricingSheetValueMessage ListedValueOf(OptionChainBoard board, int option, double? typedVolatility, OptionValuationReading? atItsVolatility)
    {
        double Measure(string name) => board.Measures[TraderBoardMeasures.IndexOf(name)][option];
        if (typedVolatility is not null && atItsVolatility is null)
        {
            return PricingSheetValueMessage.Refused("NoSpot");
        }

        return new PricingSheetValueMessage(
            PricingSheetValueMessage.Listed,
            null,
            Measure("TheoreticalValue"),
            atItsVolatility?.TheoreticalValue ?? Measure("DeskFairValue"),
            atItsVolatility?.Delta ?? Measure("Delta"),
            atItsVolatility?.Gamma ?? Measure("Gamma"),
            atItsVolatility?.Vega ?? Measure("Vega"),
            atItsVolatility?.Theta ?? Measure("Theta"),
            Measure("BidPrice"),
            Measure("AskPrice"),
            Measure("ModelVolatility"),
            board.Forward,
            typedVolatility ?? Measure("DeskVolatility"));
    }

    private static PricingSheetValueMessage UnlistedValueOf(UnlistedOptionReading reading) =>
        reading.Refusal is { } refusal
            ? PricingSheetValueMessage.Refused(refusal)
            : new PricingSheetValueMessage(
                PricingSheetValueMessage.Unlisted,
                null,
                reading.TheoreticalValue ?? double.NaN,
                reading.TheoreticalValue ?? double.NaN,
                reading.Delta ?? double.NaN,
                reading.Gamma ?? double.NaN,
                reading.Vega ?? double.NaN,
                reading.Theta ?? double.NaN,
                double.NaN,
                double.NaN,
                reading.Volatility ?? double.NaN,
                reading.Forward ?? double.NaN,
                reading.Volatility ?? double.NaN);

    private static int? ListedIndexOf(OptionChainBoard board, double strike, bool isCall)
    {
        var composition = board.Composition;
        for (var option = 0; option < composition.OptionIds.Length; option++)
        {
            if (composition.IsCall[option] == isCall && Math.Abs(composition.Strikes[option] - strike) <= StrikeTolerance * Math.Max(1, Math.Abs(strike)))
            {
                return option;
            }
        }

        return null;
    }
}

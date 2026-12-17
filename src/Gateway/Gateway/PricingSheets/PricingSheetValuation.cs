using System.Globalization;
using Gateway.OptionChainStreaming;
using Microsoft.AspNetCore.SignalR;
using Pricing.Contracts;

namespace Gateway.PricingSheets;

public sealed record PricingSheetRowMessage(string UnderlyingSymbol, string ExpiryDate, double Strike, string Right);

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
    double Forward)
{
    public const string Listed = "Listed";
    public const string Unlisted = "Unlisted";
    public const string Unavailable = "Unavailable";

    public static PricingSheetValueMessage Refused(string refusal) =>
        new(Unavailable, refusal, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);
}

public sealed class PricingSheetValuation(OptionChainFeeds feeds, IGrainFactory grainFactory, TimeProvider timeProvider)
{
    public const int MostRowsPerCall = 500;
    public const int MostChainsPerCall = 20;
    private const double StrikeTolerance = 1e-9;
    private static readonly TimeSpan BoardWait = TimeSpan.FromSeconds(3);

    public async Task<PricingSheetValueMessage[]> ValueAsync(IReadOnlyList<PricingSheetRowMessage> rows, CancellationToken cancellationToken)
    {
        if (rows.Count > MostRowsPerCall)
        {
            throw new HubException($"A pricing sheet holds at most {MostRowsPerCall} rows.");
        }

        var chains = rows.Select(ChainOf).Where(chain => chain is not null).Distinct().ToArray();
        if (chains.Length > MostChainsPerCall)
        {
            throw new HubException($"A pricing sheet spans at most {MostChainsPerCall} chains.");
        }

        var boards = new Dictionary<(string, DateOnly), OptionChainBoard?>();
        foreach (var chain in chains)
        {
            boards[chain!.Value] = await LatestBoardAsync(chain.Value.Underlying, chain.Value.Expiry, cancellationToken);
        }

        var values = new PricingSheetValueMessage[rows.Count];
        for (var index = 0; index < rows.Count; index++)
        {
            values[index] = await ValueOfAsync(rows[index], boards);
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

    private async Task<PricingSheetValueMessage> ValueOfAsync(PricingSheetRowMessage row, Dictionary<(string, DateOnly), OptionChainBoard?> boards)
    {
        if (ChainOf(row) is not { } chain || row.Right is not ("Call" or "Put") || !(row.Strike > 0) || !double.IsFinite(row.Strike))
        {
            return PricingSheetValueMessage.Refused("InvalidTerms");
        }

        if (boards[chain] is { } board && ListedIndexOf(board, row.Strike, row.Right == "Call") is { } option)
        {
            double Measure(string name) => board.Measures[TraderBoardMeasures.IndexOf(name)][option];
            return new PricingSheetValueMessage(
                PricingSheetValueMessage.Listed,
                null,
                Measure("TheoreticalValue"),
                Measure("DeskFairValue"),
                Measure("Delta"),
                Measure("Gamma"),
                Measure("Vega"),
                Measure("Theta"),
                Measure("BidPrice"),
                Measure("AskPrice"),
                Measure("ModelVolatility"),
                board.Forward);
        }

        var reading = await grainFactory.GetGrain<IUnderlyingGrain>(chain.Underlying)
            .ValueUnlistedOptionAsync(chain.Expiry, row.Strike, row.Right == "Call" ? OptionRightCode.Call : OptionRightCode.Put);
        return reading.Refusal is { } refusal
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
                reading.Forward ?? double.NaN);
    }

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

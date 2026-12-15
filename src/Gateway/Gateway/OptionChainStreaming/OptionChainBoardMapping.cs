using System.Globalization;
using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public static class OptionChainBoardMapping
{
    public static OptionChainBoard ToBoard(this OptionChainTheoreticalValuesUpdate update, OptionChainComposition? previousComposition)
    {
        var values = update.Values;
        var composition = previousComposition is not null && HasSameComposition(previousComposition, values)
            ? previousComposition
            : ComposeChain(values);
        var measures = new double[TraderBoardMeasures.All.Length][];
        for (var measure = 0; measure < measures.Length; measure++)
        {
            measures[measure] = TraderBoardMeasures.All[measure].ColumnOf(values);
        }

        return new OptionChainBoard(
            update.UnderlyingSymbol,
            update.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            update.Sequence,
            update.ValuedAt.ToUnixTimeMilliseconds(),
            update.SpotPrice,
            update.SpotQuotedAt.ToUnixTimeMilliseconds(),
            update.PricingParametersVersion,
            update.ModelVolatility,
            update.Forward,
            update.IsSpotStale,
            update.IsExpired,
            composition,
            measures);
    }

    private static bool HasSameComposition(OptionChainComposition composition, OptionTheoreticalValueColumns values)
    {
        if (composition.OptionCount != values.OptionCount)
        {
            return false;
        }

        for (var index = 0; index < values.OptionCount; index++)
        {
            if (composition.Strikes[index].CompareTo(values.Strikes[index]) != 0 || composition.IsCall[index] != (values.Rights[index] == OptionRightCode.Call))
            {
                return false;
            }
        }

        return true;
    }

    private static OptionChainComposition ComposeChain(OptionTheoreticalValueColumns values) =>
        new(
            [.. values.OptionIds.Select(optionId => optionId.ToString())],
            [.. values.Rights.Select(right => right == OptionRightCode.Call)],
            [.. values.Strikes]);
}

namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.OptionTheoreticalValueColumns")]
public sealed record OptionTheoreticalValueColumns(
    [property: Id(0)] Guid[] OptionIds,
    [property: Id(1)] OptionRightCode[] Rights,
    [property: Id(2)] double[] Strikes,
    [property: Id(3)] double[] TheoreticalValues,
    [property: Id(4)] double[] Deltas,
    [property: Id(5)] double[] Gammas,
    [property: Id(6)] double[] Vegas,
    [property: Id(7)] double[] Thetas,
    [property: Id(8)] double[] Rhos,
    [property: Id(9)] double[] BidPrices,
    [property: Id(10)] double[] AskPrices,
    [property: Id(11)] double[] BidImpliedVolatilities,
    [property: Id(12)] double[] MidImpliedVolatilities,
    [property: Id(13)] double[] AskImpliedVolatilities,
    [property: Id(14)] double[] MarkImpliedVolatilities,
    [property: Id(15)] double[] TickSizes,
    [property: Id(16)] double[] BidAmounts,
    [property: Id(17)] double[] AskAmounts,
    [property: Id(18)] double[] ModelVolatilities,
    [property: Id(19)] int[] BidVenues,
    [property: Id(20)] int[] AskVenues,
    [property: Id(21)] double[]? DeskFairValues = null,
    [property: Id(22)] double[]? DeskVolatilities = null)
{
    public int OptionCount => OptionIds.Length;

    public int IndexOf(Guid optionId) => Array.IndexOf(OptionIds, optionId);

    public OptionTheoreticalValueColumns Only(IReadOnlyCollection<Guid> optionIds)
    {
        var indices = optionIds.Select(IndexOf).Where(index => index >= 0).Distinct().ToArray();
        T[] Pick<T>(T[] column) => [.. indices.Select(index => column[index])];
        return new(
            Pick(OptionIds), Pick(Rights), Pick(Strikes), Pick(TheoreticalValues), Pick(Deltas), Pick(Gammas), Pick(Vegas), Pick(Thetas), Pick(Rhos),
            Pick(BidPrices), Pick(AskPrices), Pick(BidImpliedVolatilities), Pick(MidImpliedVolatilities), Pick(AskImpliedVolatilities), Pick(MarkImpliedVolatilities),
            Pick(TickSizes), Pick(BidAmounts), Pick(AskAmounts), Pick(ModelVolatilities), Pick(BidVenues), Pick(AskVenues),
            DeskFairValues is { } fairValues ? Pick(fairValues) : null,
            DeskVolatilities is { } volatilities ? Pick(volatilities) : null);
    }

    public OptionTheoreticalValueLine LineAt(int index) =>
        new(
            OptionIds[index],
            Rights[index],
            Strikes[index],
            TheoreticalValues[index],
            Deltas[index],
            Gammas[index],
            Vegas[index],
            Thetas[index],
            Rhos[index],
            BidPrices[index],
            AskPrices[index],
            BidImpliedVolatilities[index],
            MidImpliedVolatilities[index],
            AskImpliedVolatilities[index],
            MarkImpliedVolatilities[index],
            TickSizes[index],
            BidAmounts[index],
            AskAmounts[index],
            ModelVolatilities[index],
            BidVenues[index],
            AskVenues[index],
            DeskFairValues is { } fairValues ? fairValues[index] : TheoreticalValues[index],
            DeskVolatilities is { } volatilities ? volatilities[index] : ModelVolatilities[index]);

    public static OptionTheoreticalValueColumns Of(IReadOnlyList<OptionTheoreticalValueLine> lines) =>
        new(
            [.. lines.Select(line => line.OptionId)],
            [.. lines.Select(line => line.Right)],
            [.. lines.Select(line => line.Strike)],
            [.. lines.Select(line => line.TheoreticalValue)],
            [.. lines.Select(line => line.Delta)],
            [.. lines.Select(line => line.Gamma)],
            [.. lines.Select(line => line.Vega)],
            [.. lines.Select(line => line.Theta)],
            [.. lines.Select(line => line.Rho)],
            [.. lines.Select(line => line.BidPrice)],
            [.. lines.Select(line => line.AskPrice)],
            [.. lines.Select(line => line.BidImpliedVolatility)],
            [.. lines.Select(line => line.MidImpliedVolatility)],
            [.. lines.Select(line => line.AskImpliedVolatility)],
            [.. lines.Select(line => line.MarkImpliedVolatility)],
            [.. lines.Select(line => line.TickSize)],
            [.. lines.Select(line => line.BidAmount)],
            [.. lines.Select(line => line.AskAmount)],
            [.. lines.Select(line => line.ModelVolatility)],
            [.. lines.Select(line => line.BidVenue)],
            [.. lines.Select(line => line.AskVenue)],
            [.. lines.Select(line => double.IsNaN(line.DeskFairValue) ? line.TheoreticalValue : line.DeskFairValue)],
            [.. lines.Select(line => double.IsNaN(line.DeskVolatility) ? line.ModelVolatility : line.DeskVolatility)]);
}

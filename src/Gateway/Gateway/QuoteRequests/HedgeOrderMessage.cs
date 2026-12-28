using System.Globalization;
using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public sealed record HedgeOrderRequestMessage(
    string UnderlyingSymbol,
    string Side,
    string Units,
    string Strategy,
    int DurationInMinutes,
    string? LimitPrice = null,
    string? ParticipationRate = null,
    string? ShownSize = null);

public sealed record HedgeOrderMessage(
    string OrderId,
    string UnderlyingSymbol,
    string Side,
    string Units,
    string Strategy,
    long StartsAtUnixMilliseconds,
    long EndsAtUnixMilliseconds,
    string? LimitPrice,
    string State,
    string Filled,
    string? AveragePrice,
    string? ArrivalPrice,
    string? TimeWeightedPrice,
    string BenchmarkSource,
    int SliceCount,
    string? Refusal,
    string[] Actions,
    string? ParticipationRate,
    string? ShownSize,
    bool FollowsVolumeProfile,
    string Fees)
{
    public static HedgeOrderMessage Of(HedgeOrderView view) =>
        new(
            view.OrderId.ToString(),
            view.Terms?.UnderlyingSymbol ?? string.Empty,
            view.Terms?.Side ?? string.Empty,
            WireOf(view.Terms?.Units ?? 0m),
            view.Terms?.Strategy ?? string.Empty,
            view.Terms?.StartsAt.ToUnixTimeMilliseconds() ?? 0,
            view.Terms?.EndsAt.ToUnixTimeMilliseconds() ?? 0,
            OptionalWireOf(view.Terms?.LimitPrice),
            view.State,
            WireOf(view.Filled),
            OptionalWireOf(view.AveragePrice),
            OptionalWireOf(view.ArrivalPrice),
            OptionalWireOf(view.TimeWeightedPrice),
            view.BenchmarkSource,
            view.Slices.Count,
            view.Refusal,
            [.. view.Actions ?? []],
            view.Terms is { ParticipationRate: > 0m and var rate } ? WireOf(rate) : null,
            OptionalWireOf(view.Terms?.ShownSize),
            view.FollowsVolumeProfile,
            WireOf(view.Slices.Sum(slice => slice.Fees)));

    private static string WireOf(decimal amount) => amount.ToString(CultureInfo.InvariantCulture);

    private static string? OptionalWireOf(decimal? amount) => amount is { } value ? WireOf(value) : null;
}

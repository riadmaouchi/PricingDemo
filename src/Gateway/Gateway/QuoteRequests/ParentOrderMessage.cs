using System.Globalization;
using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public sealed record ParentOrderTradeMessage(string RequestId, string Quantity, string Price, long AtUnixMilliseconds);

public sealed record ParentOrderMessage(
    string OrderId,
    string ClientId,
    string? ClientName,
    string OptionId,
    string UnderlyingSymbol,
    string ExpiryDate,
    string Strike,
    string Right,
    string Side,
    string Quantity,
    long StartsAtUnixMilliseconds,
    long EndsAtUnixMilliseconds,
    string? LimitPrice,
    string State,
    string QuantityDone,
    string? AveragePrice,
    string? OpenChildRequest,
    ParentOrderTradeMessage[] Trades,
    string? Refusal,
    string[] Actions)
{
    private const string StopAction = "Stop";

    public static ParentOrderMessage ForClient(ParentOrderView view) => Of(view) with { Actions = [.. (view.Actions ?? []).Where(action => action == StopAction)] };

    public static ParentOrderMessage ForDesk(ParentOrderView view) => Of(view);

    private static ParentOrderMessage Of(ParentOrderView view) =>
        new(
            view.OrderId.ToString(),
            view.Terms?.ClientId ?? string.Empty,
            view.Terms?.ClientName,
            view.Terms?.OptionId.ToString() ?? string.Empty,
            view.Terms?.UnderlyingSymbol ?? string.Empty,
            view.Terms?.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
            WireOf(view.Terms?.Strike ?? 0m),
            view.Terms?.Right ?? string.Empty,
            view.Terms?.Side ?? string.Empty,
            WireOf(view.Terms?.Quantity ?? 0m),
            view.Terms?.StartsAt.ToUnixTimeMilliseconds() ?? 0,
            view.Terms?.EndsAt.ToUnixTimeMilliseconds() ?? 0,
            OptionalWireOf(view.Terms?.LimitPrice),
            view.State,
            WireOf(view.QuantityDone),
            OptionalWireOf(view.AveragePrice),
            view.OpenChildRequest?.ToString(),
            [.. view.Trades.Select(trade => new ParentOrderTradeMessage(trade.RequestId.ToString(), WireOf(trade.Quantity), WireOf(trade.Price), trade.At.ToUnixTimeMilliseconds()))],
            view.Refusal,
            [.. view.Actions ?? []]);

    private static string WireOf(decimal amount) => amount.ToString(CultureInfo.InvariantCulture);

    private static string? OptionalWireOf(decimal? amount) => amount is { } value ? WireOf(value) : null;
}

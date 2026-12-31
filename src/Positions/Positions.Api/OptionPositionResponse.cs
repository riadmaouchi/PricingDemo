using HttpApiConventions;
using Positions.Entities;

namespace Positions.Api;

public sealed record OptionPositionResponse(
    Guid OptionId,
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    decimal Strike,
    [property: WordsOf<OptionRight>] string Right,
    decimal NetQuantity,
    decimal AverageOpenPrice,
    decimal RealizedProfitAndLoss,
    int TradeCount,
    DateTimeOffset? LastTradedAt)
{
    public static OptionPositionResponse Of(OptionPosition position) =>
        new(
            position.Option.OptionId,
            position.Option.UnderlyingSymbol,
            position.Option.ExpiryDate,
            position.Option.Strike,
            position.Option.Right.ToString(),
            position.NetQuantity,
            position.AverageOpenPrice,
            position.RealizedProfitAndLoss,
            position.TradeCount,
            position.LastTradedAt);
}

namespace Positions.Entities;

public enum BookGapKind
{
    TradeNotBooked,
    TradeBookedDifferently,
    TradeNeverSettled,
    PositionApartFromItsTrades,
    ExpiredPositionNotSettled,
}

public sealed record SettledTradeLeg(Guid RequestId, Guid OptionId, decimal DeskQuantity, DateTimeOffset SettledAt);

public sealed record SettledLegBooking(Guid RequestId, Guid OptionId, decimal SettledQuantity, decimal? BookedQuantity);

public sealed record UnsettledBooking(Guid RequestId, Guid OptionId, decimal BookedQuantity);

public sealed record PositionAgainstItsTrades(Guid OptionId, decimal NetQuantity, decimal TradedQuantity);

public sealed record BookGap(BookGapKind Kind, Guid OptionId, Guid? RequestId, decimal ExpectedQuantity, decimal BookedQuantity)
{
    public static BookGap? Of(SettledLegBooking leg) =>
        leg.BookedQuantity == leg.SettledQuantity
            ? null
            : new BookGap(leg.BookedQuantity is null ? BookGapKind.TradeNotBooked : BookGapKind.TradeBookedDifferently, leg.OptionId, leg.RequestId, leg.SettledQuantity, leg.BookedQuantity ?? 0m);

    public static BookGap Of(UnsettledBooking booking) => new(BookGapKind.TradeNeverSettled, booking.OptionId, booking.RequestId, 0m, booking.BookedQuantity);

    public static BookGap? Of(PositionAgainstItsTrades position) =>
        position.NetQuantity == position.TradedQuantity ? null : new BookGap(BookGapKind.PositionApartFromItsTrades, position.OptionId, null, position.TradedQuantity, position.NetQuantity);

    public static BookGap OfExpired(OptionPosition position) => new(BookGapKind.ExpiredPositionNotSettled, position.Option.OptionId, null, 0m, position.NetQuantity);
}

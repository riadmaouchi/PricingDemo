using System.Security.Cryptography;
using System.Text;

namespace Positions.Entities;

public static class ExpirySettlement
{
    public const string SettledBy = "expiry-settlement";

    public static readonly TimeOnly SettlementTime = new(8, 0);

    public static DateTimeOffset SettlesAt(DateOnly expiryDate) => new(expiryDate.ToDateTime(SettlementTime), TimeSpan.Zero);

    public static decimal IntrinsicValueAt(PositionedOption option, decimal deliveryPrice) =>
        option.Right == OptionRight.Call ? Math.Max(deliveryPrice - option.Strike, 0m) : Math.Max(option.Strike - deliveryPrice, 0m);

    public static Guid SettlementIdOf(PositionedOption option)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes($"{SettledBy}:{option.OptionId}:{option.ExpiryDate:yyyy-MM-dd}"));
        return new Guid(digest.AsSpan(0, 16));
    }

    public static BookedTrade SettlementOf(OptionPosition position, decimal deliveryPrice)
    {
        if (position.IsFlat)
        {
            throw new InvalidOperationException($"Position of option {position.Option.OptionId} is flat: nothing to settle.");
        }

        return new BookedTrade(
            SettlementIdOf(position.Option),
            position.Option,
            position.NetQuantity > 0 ? DeskSide.Sell : DeskSide.Buy,
            Math.Abs(position.NetQuantity),
            IntrinsicValueAt(position.Option, deliveryPrice),
            SettlesAt(position.Option.ExpiryDate),
            new TradeOrigin(Guid.Empty, SettledBy, 0));
    }
}

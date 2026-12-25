namespace Positions.Entities;

public sealed class OptionPosition
{
    public OptionPosition(PositionedOption option)
    {
        Option = option;
    }

    private OptionPosition(PositionedOption option, decimal netQuantity, decimal averageOpenPrice, decimal realizedProfitAndLoss, int tradeCount, DateTimeOffset? lastTradedAt, long version)
    {
        Option = option;
        NetQuantity = netQuantity;
        AverageOpenPrice = averageOpenPrice;
        RealizedProfitAndLoss = realizedProfitAndLoss;
        TradeCount = tradeCount;
        LastTradedAt = lastTradedAt;
        Version = version;
    }

    public PositionedOption Option { get; }

    public decimal NetQuantity { get; private set; }

    public decimal AverageOpenPrice { get; private set; }

    public decimal RealizedProfitAndLoss { get; private set; }

    public int TradeCount { get; private set; }

    public DateTimeOffset? LastTradedAt { get; private set; }

    public long Version { get; private set; }

    public bool IsFlat => NetQuantity == 0;

    public static OptionPosition Restore(PositionedOption option, decimal netQuantity, decimal averageOpenPrice, decimal realizedProfitAndLoss, int tradeCount, DateTimeOffset? lastTradedAt, long version) =>
        new(option, netQuantity, averageOpenPrice, realizedProfitAndLoss, tradeCount, lastTradedAt, version);

    public void Book(BookedTrade trade)
    {
        if (trade.Option.OptionId != Option.OptionId)
        {
            throw new ArgumentException($"Trade {trade.TradeId} is on option {trade.Option.OptionId}, not on {Option.OptionId}.", nameof(trade));
        }

        if (trade.Quantity <= 0 || trade.Price < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(trade), "A booked trade has a positive quantity and a price that is not negative.");
        }

        var tradedQuantity = trade.SignedQuantity;
        if (NetQuantity == 0 || Math.Sign(NetQuantity) == Math.Sign(tradedQuantity))
        {
            var openedQuantity = Math.Abs(NetQuantity) + trade.Quantity;
            AverageOpenPrice = ((Math.Abs(NetQuantity) * AverageOpenPrice) + (trade.Quantity * trade.Price)) / openedQuantity;
            NetQuantity += tradedQuantity;
        }
        else
        {
            var closedQuantity = Math.Min(trade.Quantity, Math.Abs(NetQuantity));
            RealizedProfitAndLoss += closedQuantity * Option.ContractMultiplier * (trade.Price - AverageOpenPrice) * Math.Sign(NetQuantity);
            NetQuantity += tradedQuantity;
            AverageOpenPrice = AverageOpenPriceAfterClosing(trade.Price, tradedQuantity);
        }

        TradeCount++;
        LastTradedAt = LastTradedAt is { } last && last > trade.ExecutedAt ? last : trade.ExecutedAt;
        Version++;
    }

    public decimal UnrealizedProfitAndLossAt(decimal markPrice) => NetQuantity * Option.ContractMultiplier * (markPrice - AverageOpenPrice);

    private decimal AverageOpenPriceAfterClosing(decimal tradePrice, decimal tradedQuantity)
    {
        if (NetQuantity == 0)
        {
            return 0m;
        }

        return Math.Sign(NetQuantity) == Math.Sign(tradedQuantity) ? tradePrice : AverageOpenPrice;
    }
}

namespace Positions.Entities;

public sealed record OptionMovement(PositionedOption Option, decimal QuantityAtStart, decimal QuantityAtEnd, decimal NetPaid)
{
    public decimal? ResultBetween(decimal? priceAtStart, decimal? priceAtEnd) =>
        ValueOf(QuantityAtStart, priceAtStart) is { } valueAtStart && ValueOf(QuantityAtEnd, priceAtEnd) is { } valueAtEnd
            ? Option.ContractMultiplier * (valueAtEnd - valueAtStart - NetPaid)
            : null;

    private static decimal? ValueOf(decimal quantity, decimal? price) => quantity == 0 ? 0 : quantity * price;
}

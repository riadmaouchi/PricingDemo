namespace Quoting.Entities;

public enum QuotedRight
{
    Call,
    Put,
}

public enum ClientSide
{
    Buy,
    Sell,
}

public sealed record QuotedOption(Guid OptionId, string UnderlyingSymbol, DateOnly ExpiryDate, decimal Strike, QuotedRight Right);

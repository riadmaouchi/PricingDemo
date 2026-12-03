namespace Instruments.Entities;

public enum OptionContractRejection
{
    UnderlyingSymbolMissing,
    NoStrikeProvided,
    StrikeNotPositive,
    ExpiryNotInFuture,
    ChainTooLarge,
    ChainAlreadyListed,
}

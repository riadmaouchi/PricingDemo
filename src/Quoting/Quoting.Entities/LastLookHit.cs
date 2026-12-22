namespace Quoting.Entities;

public enum LastLookOutcome
{
    AcceptedAtThePriceSeen,
    AcceptedAtABetterPrice,
    Refused,
}

public sealed record LastLookHit(
    DateTimeOffset At,
    ClientSide Side,
    long SeenVersion,
    decimal? SeenPrice,
    long? ServedVersion,
    decimal? ServedPrice,
    AcceptanceRejection? Refusal)
{
    public LastLookOutcome Outcome
    {
        get
        {
            if (Refusal is not null)
            {
                return LastLookOutcome.Refused;
            }

            return ServedVersion == SeenVersion ? LastLookOutcome.AcceptedAtThePriceSeen : LastLookOutcome.AcceptedAtABetterPrice;
        }
    }

    public decimal? ImprovementForTheClient
    {
        get
        {
            if (Outcome != LastLookOutcome.AcceptedAtABetterPrice || SeenPrice is not { } seen || ServedPrice is not { } served)
            {
                return null;
            }

            return Side == ClientSide.Buy ? seen - served : served - seen;
        }
    }
}

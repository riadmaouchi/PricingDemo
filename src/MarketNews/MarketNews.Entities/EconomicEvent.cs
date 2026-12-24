namespace MarketNews.Entities;

public enum EconomicEventKind
{
    CentralBankDecision,
    CentralBankPressConference,
    Inflation,
    Employment,
    GrossDomesticProduct,
    ConsumerSpending,
}

public sealed record EconomicEvent(EconomicEventKind Kind, DateTimeOffset ScheduledAt, string Source);

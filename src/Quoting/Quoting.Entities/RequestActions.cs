namespace Quoting.Entities;

public enum RequestAction
{
    Hit,
    Cancel,
    AskAgain,
    AdjustAutomaticPricing,
    PriceManually,
    PriceByLeg,
    ShiftVolatility,
    Pull,
    Resume,
    Reject,
    Assign,
}

public enum RequestReader
{
    Client,
    Trader,
}

public readonly record struct RequestSituation(QuoteStreamStatus Status, bool HasExecutableQuote, bool IsPackage, bool IsDeskHalted)
{
    public bool IsOpen => Status is QuoteStreamStatus.Streaming or QuoteStreamStatus.Pulled;
}

public static class RequestActions
{
    public static IReadOnlyList<RequestAction> AllowedTo(RequestReader reader, RequestSituation situation) =>
        reader == RequestReader.Client ? ForTheClient(situation) : ForTheTrader(situation);

    private static List<RequestAction> ForTheClient(RequestSituation situation)
    {
        var allowed = new List<RequestAction>();
        if (situation is { Status: QuoteStreamStatus.Streaming, HasExecutableQuote: true, IsDeskHalted: false })
        {
            allowed.Add(RequestAction.Hit);
        }

        if (situation.IsOpen)
        {
            allowed.Add(RequestAction.Cancel);
        }
        else if (situation.Status is not QuoteStreamStatus.Accepted)
        {
            allowed.Add(RequestAction.AskAgain);
        }

        return allowed;
    }

    private static List<RequestAction> ForTheTrader(RequestSituation situation)
    {
        if (!situation.IsOpen)
        {
            return [];
        }

        List<RequestAction> allowed = [RequestAction.AdjustAutomaticPricing, RequestAction.PriceManually];
        if (situation.IsPackage)
        {
            allowed.Add(RequestAction.PriceByLeg);
        }

        allowed.Add(RequestAction.ShiftVolatility);
        if (situation.Status is QuoteStreamStatus.Streaming)
        {
            allowed.Add(RequestAction.Pull);
        }
        else if (!situation.IsDeskHalted)
        {
            allowed.Add(RequestAction.Resume);
        }

        allowed.Add(RequestAction.Reject);
        allowed.Add(RequestAction.Assign);
        return allowed;
    }
}

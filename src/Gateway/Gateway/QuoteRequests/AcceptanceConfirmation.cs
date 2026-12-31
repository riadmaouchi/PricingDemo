using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public static class AcceptanceConfirmation
{
    public static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PauseBetweenReadings = TimeSpan.FromMilliseconds(100);

    public static async Task<AcceptanceOutcome> ConfirmedByAsync(this Task<AcceptanceOutcome> accepting, IQuoteStreamGrain stream, TimeProvider timeProvider)
    {
        var outcome = await accepting;
        if (outcome.Rejection != AcceptanceOutcome.Unconfirmed)
        {
            return outcome;
        }

        var askedAt = timeProvider.GetTimestamp();
        while (timeProvider.GetElapsedTime(askedAt) is var elapsed && elapsed < LongestWait)
        {
            try
            {
                var view = await stream.DescribeAsync().WaitAsync(LongestWait - elapsed, timeProvider);
                return view is { Status: "Accepted", TradePrice: { } price }
                    ? new AcceptanceOutcome(true, null, view.TradeId, price)
                    : new AcceptanceOutcome(false, AcceptanceOutcome.NotRecorded, null, null);
            }
            catch (Exception)
            {
                await Task.Delay(PauseBetweenReadings, timeProvider);
            }
        }

        return outcome;
    }
}

using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public static class RequestOpening
{
    public static async Task<QuoteStreamView> OpenDespiteAnInterruptionAsync(this IQuoteStreamGrain stream, StreamRequest request)
    {
        try
        {
            return await stream.OpenAsync(request);
        }
        catch (Exception interruption) when (IsAnInterruption(interruption))
        {
            return await stream.OpenAsync(request)
                ?? throw new QuoteStreamUnavailableException("The request could not be recorded.", interruption);
        }
    }

    private static bool IsAnInterruption(Exception exception) =>
        exception is not (QuoteRequestRefusedException or QuoteStreamUnavailableException or ArgumentException or OperationCanceledException or TimeoutException);
}

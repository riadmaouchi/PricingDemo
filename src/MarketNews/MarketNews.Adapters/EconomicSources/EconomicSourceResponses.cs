using System.Text.Json;
using Polly.Timeout;

namespace MarketNews.Adapters.EconomicSources;

public static class EconomicSourceResponses
{
    public static async Task<IReadOnlyList<TEvent>?> ReadOrNothingAsync<TEvent>(Func<Task<IReadOnlyList<TEvent>>> read, CancellationToken cancellationToken)
    {
        try
        {
            return await read();
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TimeoutRejectedException or JsonException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }
}

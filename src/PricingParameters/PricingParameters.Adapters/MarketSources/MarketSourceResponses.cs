using System.Text.Json;
using Polly.Timeout;

namespace PricingParameters.Adapters.MarketSources;

public static class MarketSourceResponses
{
    public static async Task<TResponse?> ReadOrNothingAsync<TResponse>(Func<Task<TResponse>> readFromMarketSource)
        where TResponse : class
    {
        try
        {
            return await readFromMarketSource();
        }
        catch (Exception exception) when (exception is HttpRequestException or TimeoutRejectedException or JsonException or TaskCanceledException)
        {
            return null;
        }
    }
}

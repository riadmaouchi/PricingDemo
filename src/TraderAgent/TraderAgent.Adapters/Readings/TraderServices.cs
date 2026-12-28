using System.Net.Http.Headers;
using System.Text.Json;

namespace TraderAgent.Adapters.Readings;

internal sealed class TraderServices(IHttpClientFactory clients, ISignedInTrader trader)
{
    public async Task<TReading> ReadAsync<TReading>(string service, string path, string whenUnread, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", trader.AccessToken);
        try
        {
            using var response = await clients.CreateClient(service).SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<TReading>(cancellationToken) ?? throw new JsonException($"{service} answered nothing.");
        }
        catch (Exception unread) when (unread is HttpRequestException or JsonException)
        {
            throw new ReadingUnavailableException(whenUnread, unread);
        }
    }
}

using System.Text.Json;
using Polly.Timeout;

namespace MarketNews.Adapters;

public static class NewsSourceResponses
{
    public static async Task<IReadOnlyList<TNews>?> ReadOrNothingAsync<TNews>(Func<Task<IReadOnlyList<TNews>?>> read, CancellationToken cancellationToken)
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

    public static async Task<IReadOnlyList<TNews>?> ReadCategoriesAsync<TNews>(
        IEnumerable<string> categories,
        Func<string, Task<IReadOnlyList<TNews>?>> read,
        CancellationToken cancellationToken)
    {
        var news = new List<TNews>();
        foreach (var category in categories)
        {
            if (await ReadOrNothingAsync(() => read(category), cancellationToken) is not { } published)
            {
                return null;
            }

            news.AddRange(published);
        }

        return news;
    }
}

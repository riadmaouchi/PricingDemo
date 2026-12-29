namespace MarketData.UseCases;

public static class PublicationRound
{
    public static async Task<IReadOnlyList<T>> PublishAsync<T>(IReadOnlyList<T> messages, Func<T, ValueTask<bool>> publish)
    {
        if (messages.Count == 0 || !await publish(messages[0]))
        {
            return messages;
        }

        var taken = await Task.WhenAll(messages.Skip(1).Select(async message => await publish(message)).ToArray().AsEnumerable());
        return [.. messages.Skip(1).Where((_, index) => !taken[index])];
    }
}

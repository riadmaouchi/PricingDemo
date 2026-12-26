namespace TraderAgent.UseCases;

public sealed class ActionsOfATurn : IDisposable
{
    private readonly SemaphoreSlim oneActionAtATime = new(1, 1);

    public async Task<ActionAnswer> TakeInTurnAsync(Func<Task<ActionAnswer>> propose)
    {
        await oneActionAtATime.WaitAsync();
        try
        {
            return await propose();
        }
        finally
        {
            oneActionAtATime.Release();
        }
    }

    public void Dispose() => oneActionAtATime.Dispose();
}

namespace MarketData.UseCases;

public interface IRelayRoundEnd
{
    Task FinishRoundAsync(DateTimeOffset roundStartedAt, CancellationToken cancellationToken);
}

public sealed class NothingAtTheEndOfARound : IRelayRoundEnd
{
    public Task FinishRoundAsync(DateTimeOffset roundStartedAt, CancellationToken cancellationToken) => Task.CompletedTask;
}

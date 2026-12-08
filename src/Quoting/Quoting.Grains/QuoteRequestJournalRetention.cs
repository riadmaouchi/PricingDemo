namespace Quoting.Grains;

public interface IQuoteRequestJournalRetention
{
    Task KeepForAsync(GrainId request, TimeSpan retention);
}

public sealed class JournalsKeptForever : IQuoteRequestJournalRetention
{
    public Task KeepForAsync(GrainId request, TimeSpan retention) => Task.CompletedTask;
}

namespace Quoting.Grains;

public sealed class RequestKeeping(IRequestMemory memory, IQuoteRequestJournalRetention retention, IGrainContextAccessor grain)
{
    private readonly GrainId request = grain.GrainContext.GrainId;

    public KeptRequest? Recall() => memory.Recall();

    public Task KeepAsync(KeptRequest kept) => memory.KeepAsync(kept);

    public Task KeepOnlyForAsync(TimeSpan duration) => retention.KeepForAsync(request, duration);
}

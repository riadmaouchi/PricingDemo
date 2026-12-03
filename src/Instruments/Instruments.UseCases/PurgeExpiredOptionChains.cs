namespace Instruments.UseCases;

public sealed class PurgeExpiredOptionChains(IOptionContractRepository repository, TimeProvider timeProvider)
{
    public static readonly TimeSpan DefaultRetention = TimeSpan.FromDays(90);

    public Task<int> ExecuteAsync(TimeSpan retention, CancellationToken cancellationToken) =>
        repository.DeleteChainsExpiredBeforeAsync(DateOnly.FromDateTime((timeProvider.GetUtcNow() - retention).UtcDateTime), cancellationToken);
}

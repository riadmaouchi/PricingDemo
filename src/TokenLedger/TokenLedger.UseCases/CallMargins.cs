using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public interface IMarginCalls
{
    Task<IReadOnlyList<string>> ListAccountsToMeasureAsync(CancellationToken cancellationToken);

    Task<bool> CallAsync(MarginCall call, CancellationToken cancellationToken);

    Task<bool> MeetAsync(string accountId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<MarginCall>> ListAsync(string? accountId, bool openOnly, int count, CancellationToken cancellationToken);
}

public sealed record MarginRound(int Called, int Met, int NotMeasured);

public sealed class CallMargins(IMarginCalls calls, MeasureMargins measureMargins, TimeProvider timeProvider)
{
    public async Task<MarginRound> CallAsync(CancellationToken cancellationToken)
    {
        var margins = await measureMargins.MeasureAsync(await calls.ListAccountsToMeasureAsync(cancellationToken), cancellationToken);
        var now = timeProvider.GetUtcNow();
        var (called, met) = (0, 0);
        foreach (var margin in margins.Where(margin => margin.IsMeasured))
        {
            if (margin.TokensMissing is > 0m and var missing)
            {
                called += await calls.CallAsync(new MarginCall(margin.AccountId, missing, now), cancellationToken) ? 1 : 0;
            }
            else
            {
                met += await calls.MeetAsync(margin.AccountId, now, cancellationToken) ? 1 : 0;
            }
        }

        return new MarginRound(called, met, margins.Count(margin => !margin.IsMeasured));
    }
}

public sealed class BrowseMarginCalls(IMarginCalls calls)
{
    public const int MostCalls = 200;

    public Task<IReadOnlyList<MarginCall>> ListAsync(string? accountId, bool openOnly, int count, CancellationToken cancellationToken) =>
        calls.ListAsync(accountId, openOnly, Math.Clamp(count, 1, MostCalls), cancellationToken);
}

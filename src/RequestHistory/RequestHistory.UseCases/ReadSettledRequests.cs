using RequestHistory.Entities;

namespace RequestHistory.UseCases;

public sealed class ReadSettledRequests(IRequestArchive archive)
{
    public static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(31);

    public IAsyncEnumerable<ArchivedRequest>? OfUnderlyingBetween(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(underlyingSymbol) || before <= from || before - from > LongestPeriod)
        {
            return null;
        }

        var underlying = underlyingSymbol.Trim().ToUpperInvariant();
        return archive.SettledBetweenAsync(from, before, cancellationToken).Where(request => request.UnderlyingSymbol == underlying);
    }
}

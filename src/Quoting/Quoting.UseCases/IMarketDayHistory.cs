using Quoting.Entities;

namespace Quoting.UseCases;

public interface IMarketDayHistory
{
    Task<IReadOnlyList<MarketDay>> FinishedDaysOfAsync(string underlyingSymbol);
}

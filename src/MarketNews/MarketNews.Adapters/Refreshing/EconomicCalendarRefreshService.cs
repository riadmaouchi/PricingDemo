using MarketNews.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketNews.Adapters.Refreshing;

public sealed class EconomicCalendarRefreshService(
    IServiceScopeFactory scopeFactory,
    IOptions<MarketNewsOptions> options,
    TimeProvider timeProvider,
    ILogger<EconomicCalendarRefreshService> logger)
    : NewsRefreshService(scopeFactory, options.Value.CalendarRefreshInterval, timeProvider, logger)
{
    protected override async Task<IReadOnlyList<string>> SourcesLeftUnreadAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        [.. (await services.GetRequiredService<RefreshEconomicCalendar>().RefreshAsync(cancellationToken)).Where(refresh => !refresh.IsRead).Select(refresh => refresh.Source)];
}

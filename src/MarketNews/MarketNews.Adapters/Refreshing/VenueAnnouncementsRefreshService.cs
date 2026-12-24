using MarketNews.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketNews.Adapters.Refreshing;

public sealed class VenueAnnouncementsRefreshService(
    IServiceScopeFactory scopeFactory,
    IOptions<MarketNewsOptions> options,
    TimeProvider timeProvider,
    ILogger<VenueAnnouncementsRefreshService> logger)
    : NewsRefreshService(scopeFactory, options.Value.AnnouncementsRefreshInterval, timeProvider, logger)
{
    protected override async Task<IReadOnlyList<string>> SourcesLeftUnreadAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        [.. (await services.GetRequiredService<RefreshVenueAnnouncements>().RefreshAsync(cancellationToken)).Where(refresh => !refresh.IsRead).Select(refresh => refresh.Venue)];
}

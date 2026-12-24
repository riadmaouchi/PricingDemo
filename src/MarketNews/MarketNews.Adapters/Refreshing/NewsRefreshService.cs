using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MarketNews.Adapters.Refreshing;

public abstract partial class NewsRefreshService(IServiceScopeFactory scopeFactory, TimeSpan interval, TimeProvider timeProvider, ILogger logger) : BackgroundService
{
    protected abstract Task<IReadOnlyList<string>> SourcesLeftUnreadAsync(IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval, timeProvider);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                foreach (var source in await SourcesLeftUnreadAsync(scope.ServiceProvider, stoppingToken))
                {
                    LogSourceUnread(source);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogRefreshDeferred(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "News source {Source} could not be read, what is known is kept")]
    private partial void LogSourceUnread(string source);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refresh of the news deferred to the next round")]
    private partial void LogRefreshDeferred(Exception exception);
}

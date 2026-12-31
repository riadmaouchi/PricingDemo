using Microsoft.Extensions.Logging;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed partial class UnconfirmedTrades(IGrainFactory grains, Func<IReadOnlyList<DeskChainGreeks>, Task> releaseAsync, ILogger logger)
{
    private readonly Dictionary<Guid, IReadOnlyList<DeskChainGreeks>> reservedByRequest = [];
    private Task settling = Task.CompletedTask;

    public async Task KeepReservedAsync(Guid requestId, IReadOnlyList<DeskChainGreeks> trade)
    {
        reservedByRequest.Remove(requestId, out var earlier);
        reservedByRequest[requestId] = trade;
        if (earlier is not null)
        {
            await releaseAsync(earlier);
        }
    }

    public Task StartSettling()
    {
        if (settling.IsCompleted)
        {
            settling = SettleAsync();
        }

        return Task.CompletedTask;
    }

    private async Task SettleAsync()
    {
        foreach (var (requestId, trade) in reservedByRequest.ToArray())
        {
            try
            {
                var view = await grains.GetGrain<IQuoteStreamGrain>(requestId).DescribeAsync();
                if (!ReferenceEquals(reservedByRequest.GetValueOrDefault(requestId), trade))
                {
                    continue;
                }

                reservedByRequest.Remove(requestId);
                LogSettled(requestId, view.Status);
                if (view.Status != nameof(QuoteStreamStatus.Accepted))
                {
                    await releaseAsync(trade);
                }
            }
            catch (Exception exception)
            {
                LogStillUnconfirmed(exception, requestId);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The trade of request {RequestId}, recorded without an answer of the store, was read again: the request is {Status}")]
    private partial void LogSettled(Guid requestId, string status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The trade of request {RequestId} is still unconfirmed, its exposure stays reserved")]
    private partial void LogStillUnconfirmed(Exception exception, Guid requestId);
}

using System.Threading.Channels;
using RabbitMQ.Client;

namespace Messaging.RabbitMq;

public sealed class PublishingChannels(Func<CancellationToken, Task<IChannel>> openChannel) : IAsyncDisposable
{
    private const int KeptOpen = 8;

    private readonly Channel<IChannel> idle = Channel.CreateBounded<IChannel>(KeptOpen);

    public async Task PublishAsync(Func<IChannel, Task> publish, CancellationToken cancellationToken)
    {
        var channel = await TakeAsync(cancellationToken);
        try
        {
            await publish(channel);
        }
        catch
        {
            await channel.DisposeAsync();
            throw;
        }

        if (!idle.Writer.TryWrite(channel))
        {
            await channel.DisposeAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        idle.Writer.TryComplete();
        while (idle.Reader.TryRead(out var channel))
        {
            await channel.DisposeAsync();
        }
    }

    private async Task<IChannel> TakeAsync(CancellationToken cancellationToken)
    {
        while (idle.Reader.TryRead(out var channel))
        {
            if (channel.IsOpen)
            {
                return channel;
            }

            await channel.DisposeAsync();
        }

        return await openChannel(cancellationToken);
    }
}

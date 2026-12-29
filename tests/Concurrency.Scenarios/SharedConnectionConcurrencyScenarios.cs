using Messaging;
using Microsoft.Coyote.Specifications;

namespace Concurrency.Scenarios;

[ExploresConcurrencyOf(typeof(SharedConnection<>))]
public static class SharedConnectionConcurrencyScenarios
{
    private sealed class BrokerLink
    {
        public bool IsOpen { get; set; } = true;
    }

    public static async Task PublishersShareOneConnectionAndOneReplacementOnceItIsLost()
    {
        var opened = 0;
        var connection = new SharedConnection<BrokerLink>(
            async () =>
            {
                Interlocked.Increment(ref opened);
                await Task.Yield();
                return new BrokerLink();
            },
            link => link.IsOpen);

        var first = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () => await connection.OpenAsync())));
        Specification.Assert(opened == 1 && first.Distinct().Count() == 1, $"{opened} connections opened for three publishers.");

        first[0].IsOpen = false;
        var second = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () => await connection.OpenAsync())));
        Specification.Assert(opened == 2 && second.Distinct().Count() == 1 && second[0].IsOpen, $"{opened} connections opened after one was lost.");
    }

    public static async Task AFailedConnectionIsNeverSharedWithTheNextPublishers()
    {
        var attempts = 0;
        var connection = new SharedConnection<BrokerLink>(
            async () =>
            {
                var attempt = Interlocked.Increment(ref attempts);
                await Task.Yield();
                return attempt == 1 ? throw new InvalidOperationException("Broker unreachable.") : new BrokerLink();
            },
            link => link.IsOpen);

        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            try
            {
                await connection.OpenAsync();
            }
            catch (InvalidOperationException)
            {
            }
        })));

        Specification.Assert((await connection.OpenAsync()).IsOpen && attempts == 2, $"{attempts} connection attempts seen.");
    }
}

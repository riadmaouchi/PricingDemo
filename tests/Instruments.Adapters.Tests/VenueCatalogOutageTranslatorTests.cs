using System.Runtime.CompilerServices;
using Instruments.Adapters.Catalogs;
using Instruments.UseCases;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Instruments.Adapters.Tests;

public sealed class VenueCatalogOutageTranslatorTests
{
    private sealed class VenueRejectedByResilience(Exception rejection) : IOptionChainCatalog
    {
        public string VenueName => "deribit";

        public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return new ListOptionChainCommand("BTC", new DateOnly(2026, 12, 25), [60_000m], []);
            await Task.Yield();
            throw rejection;
        }
    }

    public static TheoryData<Exception> ResilienceRejections() => new()
    {
        new TimeoutRejectedException("The operation didn't complete within the allowed timeout"),
        new BrokenCircuitException("The circuit is now open"),
    };

    [Theory]
    [MemberData(nameof(ResilienceRejections))]
    public async Task A_venue_rejected_by_the_resilience_pipeline_is_reported_as_unavailable(Exception rejection)
    {
        var catalog = new VenueCatalogOutageTranslator(new VenueRejectedByResilience(rejection));
        var received = new List<ListOptionChainCommand>();

        var outage = await Should.ThrowAsync<VenueCatalogUnavailableException>(async () =>
        {
            await foreach (var chain in catalog.ListAvailableChainsAsync(TestContext.Current.CancellationToken))
            {
                received.Add(chain);
            }
        });

        outage.VenueName.ShouldBe("deribit");
        outage.InnerException.ShouldBeSameAs(rejection);
        received.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Other_failures_keep_their_own_meaning()
    {
        var catalog = new VenueCatalogOutageTranslator(new VenueRejectedByResilience(new HttpRequestException("connection reset")));

        await Should.ThrowAsync<HttpRequestException>(async () =>
        {
            await foreach (var _ in catalog.ListAvailableChainsAsync(TestContext.Current.CancellationToken))
            {
            }
        });
    }
}

using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class QuoteBlotterRestartTests(PricingClusterFixture fixture)
{
    private const string Underlying = "RFSDESKBACK";
    private const int Restarts = 10;
    private const int RequestsReportedMeanwhile = 5;
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(15);

    private async Task<QuoteStreamView> OpenRequestAsync()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(Underlying, expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(Underlying, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(Underlying).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        return await fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid())
            .OpenAsync(new StreamRequest($"client-{Guid.NewGuid():N}", call.OptionId, Underlying, expiry, 60_000m, "Call", 1m));
    }

    [Fact]
    public async Task Requests_reported_as_soon_as_the_desk_comes_back_make_it_forget_none_of_the_others()
    {
        var opened = await OpenRequestAsync();
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);

        for (var restart = 0; restart < Restarts; restart++)
        {
            var comingBack = desk.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(timeout.Token).AsTask();
            var reports = Enumerable.Range(0, RequestsReportedMeanwhile).Select(_ => desk.RecordAsync(opened with { RequestId = Guid.NewGuid() }));
            await Task.WhenAll([comingBack, .. reports]);

            (await ShowsAsync(desk, opened.RequestId, timeout.Token)).ShouldBeTrue();
        }
    }

    private static async Task<bool> ShowsAsync(IQuoteBlotterGrain desk, Guid requestId, CancellationToken cancellationToken)
    {
        await foreach (var views in desk.WatchAsync(cancellationToken))
        {
            if (views.Any(view => view.RequestId == requestId))
            {
                return true;
            }
        }

        return false;
    }
}

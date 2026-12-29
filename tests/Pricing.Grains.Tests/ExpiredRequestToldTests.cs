using Microsoft.Extensions.DependencyInjection;
using Orleans.TestingHost;
using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class ExpiredRequestToldTests : IAsyncLifetime
{
    private const string Underlying = "EXPIREDTOLD";

    private static readonly TimeSpan RequestLifetime = TimeSpan.FromMinutes(1);
    private static readonly MarketClockMovedByTheTest Clock = new();

    private readonly TestCluster cluster = new TestClusterBuilder(initialSilosCount: 1)
        .AddSiloBuilderConfigurator<PricingSiloConfigurator>()
        .AddSiloBuilderConfigurator<RequestsReadingTheMovedClock>()
        .Build();

    public async ValueTask InitializeAsync() => await cluster.DeployAsync();

    public async ValueTask DisposeAsync() => await cluster.DisposeAsync();

    [Fact]
    public async Task A_pulled_request_that_a_chain_update_finds_expired_is_told_expired()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000);
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(Underlying, expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(Underlying, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        var quoting = QuoteAMovingSpotAsync(timeout.Token);
        var stream = cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        await stream.OpenAsync(new StreamRequest("client-1", call.OptionId, Underlying, expiry, 60_000m, "Call", 10m));

        await stream.PullAsync("alice");
        (await stream.DescribeAsync()).Status.ShouldBe("Pulled");
        Clock.Advance(RequestLifetime);
        while ((await stream.DescribeAsync()).Status == "Pulled")
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }

        (await stream.DescribeAsync()).Status.ShouldBe("Expired");
        await timeout.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(quoting);
    }

    private async Task QuoteAMovingSpotAsync(CancellationToken cancellationToken)
    {
        for (var tick = 0; !cancellationToken.IsCancellationRequested; tick++)
        {
            await cluster.GrainFactory.GetGrain<IUnderlyingGrain>(Underlying).QuoteVenueSpotAsync("binance", 60_000 + tick, Clock.GetUtcNow());
            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken);
        }
    }

    private sealed class RequestsReadingTheMovedClock : ISiloConfigurator
    {
        public void Configure(ISiloBuilder siloBuilder) =>
            siloBuilder.Services
                .AddKeyedSingleton<TimeProvider>(MarketClock.Key, Clock)
                .PostConfigure<QuotingGrainOptions>(options =>
                {
                    options.StreamLifetime = RequestLifetime;
                    options.RefreshInterval = TimeSpan.FromSeconds(3);
                    options.OverdueRequestCheckInterval = TimeSpan.FromMinutes(5);
                });
    }

    private sealed class MarketClockMovedByTheTest : TimeProvider
    {
        private long advancedTicks;

        public override DateTimeOffset GetUtcNow() => TestClock.Current.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref advancedTicks));

        public void Advance(TimeSpan duration) => Interlocked.Add(ref advancedTicks, duration.Ticks);
    }
}

using Quoting.Contracts;
using Quoting.Entities;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class RequestViewsTests(PricingClusterFixture fixture)
{
    private readonly RequestViews views = new(fixture.Cluster.GrainFactory);

    [Theory]
    [InlineData(QuoteStreamStatus.Accepted)]
    [InlineData(QuoteStreamStatus.Cancelled)]
    [InlineData(QuoteStreamStatus.Expired)]
    [InlineData(QuoteStreamStatus.Rejected)]
    public async Task A_request_that_closes_while_a_price_is_being_read_still_tells_how_it_closed(QuoteStreamStatus closing)
    {
        await using var watch = views.WatchUntilClosedAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        Show(QuoteStreamStatus.Streaming);
        (await watch.MoveNextAsync()).ShouldBeTrue();

        Show(closing);

        (await watch.MoveNextAsync()).ShouldBeTrue();
        watch.Current.Status.ShouldBe(closing.ToString());
        (await watch.MoveNextAsync()).ShouldBeFalse();
    }

    [Theory]
    [InlineData(QuoteStreamStatus.Streaming)]
    [InlineData(QuoteStreamStatus.Pulled)]
    public async Task An_open_request_is_followed_until_its_next_state(QuoteStreamStatus open)
    {
        await using var watch = views.WatchUntilClosedAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        Show(open);
        (await watch.MoveNextAsync()).ShouldBeTrue();

        var next = watch.MoveNextAsync();

        next.IsCompleted.ShouldBeFalse();
        Show(QuoteStreamStatus.Cancelled);
        (await next).ShouldBeTrue();
        watch.Current.Status.ShouldBe(nameof(QuoteStreamStatus.Cancelled));
    }

    private void Show(QuoteStreamStatus status) => views.Show(ViewOf(status), status);

    private static QuoteStreamView ViewOf(QuoteStreamStatus status) => new(
        RequestId: Guid.Empty,
        ClientId: "client-1",
        OptionId: Guid.Empty,
        UnderlyingSymbol: "BTC",
        ExpiryDate: DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime),
        Strike: 60_000m,
        Right: "Call",
        Quantity: 1m,
        Status: status.ToString(),
        Mode: "Automatic",
        HalfSpreadInTicks: 1,
        SkewInTicks: 0,
        Bid: null,
        Ask: null,
        QuoteVersion: 1,
        ValidUntil: null,
        TheoreticalValue: 0,
        TickSize: 5m,
        ExpiresAt: TestClock.Current.GetUtcNow(),
        TradeSide: null,
        TradePrice: null,
        SizeTicksOnBid: 0,
        SizeTicksOnAsk: 0,
        ScreenBid: null,
        ScreenAsk: null,
        RejectionReason: null,
        Decisions: [],
        StrategyName: "Option",
        Legs: []);
}

using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Quoting.Contracts;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class UnconfirmedTradesTests
{
    private static readonly QuoteStreamView Read = new(
        Guid.NewGuid(), "client-1", Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 60_000m, "Call", 1m, "Streaming", "Automatic", 1, 0, null, null, 0, null, 0, 5m, DateTimeOffset.UnixEpoch, null, null, 0, 0, null, null, null, [], "Call", []);

    private readonly Guid requestId = Guid.NewGuid();
    private readonly IGrainFactory grains = Substitute.For<IGrainFactory>();
    private readonly IQuoteStreamGrain request = Substitute.For<IQuoteStreamGrain>();
    private readonly List<IReadOnlyList<DeskChainGreeks>> released = [];
    private readonly UnconfirmedTrades unconfirmed;

    public UnconfirmedTradesTests()
    {
        grains.GetGrain<IQuoteStreamGrain>(requestId).Returns(request);
        unconfirmed = new UnconfirmedTrades(
            grains,
            trade =>
            {
                released.Add(trade);
                return Task.CompletedTask;
            },
            NullLogger.Instance);
    }

    private static DeskChainGreeks[] TradeOf(decimal dollarDelta) => [new("BTC", new DateOnly(2027, 1, 29), dollarDelta, 0m, [])];

    [Theory]
    [InlineData("Accepted", 0)]
    [InlineData("Streaming", 1)]
    [InlineData("Expired", 1)]
    public async Task The_exposure_is_given_back_unless_the_request_read_again_holds_the_trade(string status, int releases)
    {
        request.DescribeAsync().Returns(Read with { Status = status });
        await unconfirmed.KeepReservedAsync(requestId, TradeOf(100m));

        await unconfirmed.StartSettling();
        await unconfirmed.StartSettling();

        released.Count.ShouldBe(releases);
        await request.Received(1).DescribeAsync();
    }

    [Fact]
    public async Task The_exposure_stays_reserved_until_the_request_can_be_read()
    {
        request.DescribeAsync().Returns(_ => throw new IOException("being reloaded"), _ => Read);
        await unconfirmed.KeepReservedAsync(requestId, TradeOf(100m));

        await unconfirmed.StartSettling();
        released.ShouldBeEmpty();
        await unconfirmed.StartSettling();

        released.ShouldHaveSingleItem()[0].DollarDelta.ShouldBe(100m);
    }

    [Fact]
    public async Task A_second_unconfirmed_trade_of_a_request_gives_the_first_one_back()
    {
        request.DescribeAsync().Returns(Read with { Status = "Accepted" });
        await unconfirmed.KeepReservedAsync(requestId, TradeOf(100m));
        await unconfirmed.KeepReservedAsync(requestId, TradeOf(200m));

        await unconfirmed.StartSettling();

        released.ShouldHaveSingleItem()[0].DollarDelta.ShouldBe(100m);
    }

    [Fact]
    public async Task A_trade_replaced_while_its_request_is_read_waits_for_the_next_reading()
    {
        var reading = new TaskCompletionSource<QuoteStreamView>();
        request.DescribeAsync().Returns(reading.Task, Task.FromResult(Read));
        await unconfirmed.KeepReservedAsync(requestId, TradeOf(100m));
        await unconfirmed.StartSettling();
        await unconfirmed.StartSettling();
        await unconfirmed.KeepReservedAsync(requestId, TradeOf(200m));

        reading.SetResult(Read);
        released.Select(trade => trade[0].DollarDelta).ShouldBe([100m]);
        await unconfirmed.StartSettling();

        released.Select(trade => trade[0].DollarDelta).ShouldBe([100m, 200m]);
    }
}

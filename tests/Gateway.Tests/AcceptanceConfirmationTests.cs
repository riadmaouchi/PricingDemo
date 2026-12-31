using Gateway.QuoteRequests;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Quoting.Contracts;

namespace Gateway.Tests;

public sealed class AcceptanceConfirmationTests
{
    private static readonly AcceptanceOutcome Unconfirmed = new(false, AcceptanceOutcome.Unconfirmed, null, null);
    private static readonly Guid TradeId = Guid.NewGuid();
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);
    private static readonly QuoteStreamView Read = new(
        Guid.NewGuid(), "client-1", Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 60_000m, "Call", 1m, "Streaming", "Automatic", 1, 0, null, null, 0, null, 0, 5m, DateTimeOffset.UnixEpoch, null, null, 0, 0, null, null, null, [], "Call", []);

    private readonly IQuoteStreamGrain stream = Substitute.For<IQuoteStreamGrain>();
    private readonly FakeTimeProvider clock = new();

    private Task<AcceptanceOutcome> ConfirmedAsync(AcceptanceOutcome outcome) => Task.FromResult(outcome).ConfirmedByAsync(stream, clock);

    public static TheoryData<AcceptanceOutcome> AnswersOfTheDesk =>
    [
        new AcceptanceOutcome(true, null, TradeId, 3_615m),
        new AcceptanceOutcome(false, "StaleQuote", null, null),
        new AcceptanceOutcome(false, AcceptanceOutcome.NotRecorded, null, null),
    ];

    [Theory]
    [MemberData(nameof(AnswersOfTheDesk), DisableDiscoveryEnumeration = true)]
    public async Task A_clear_answer_reaches_the_client_as_it_is(AcceptanceOutcome answer)
    {
        (await ConfirmedAsync(answer)).ShouldBe(answer);

        await stream.DidNotReceive().DescribeAsync();
    }

    [Fact]
    public async Task A_trade_the_store_did_record_is_told_as_traded()
    {
        stream.DescribeAsync().Returns(Read with { Status = "Accepted", TradePrice = 3_615m, TradeId = TradeId });

        (await ConfirmedAsync(Unconfirmed)).ShouldBe(new AcceptanceOutcome(true, null, TradeId, 3_615m));
    }

    [Fact]
    public async Task A_trade_the_store_never_recorded_is_told_as_not_traded()
    {
        stream.DescribeAsync().Returns(Read);

        (await ConfirmedAsync(Unconfirmed)).ShouldBe(new AcceptanceOutcome(false, AcceptanceOutcome.NotRecorded, null, null));
    }

    [Fact]
    public async Task A_request_still_reloading_is_read_again()
    {
        stream.DescribeAsync().Returns(_ => throw new IOException("being reloaded"), _ => Read with { Status = "Accepted", TradePrice = 3_615m, TradeId = TradeId });
        var confirmation = ConfirmedAsync(Unconfirmed);
        confirmation.IsCompleted.ShouldBeFalse();

        clock.Advance(Pause);

        (await confirmation).IsAccepted.ShouldBeTrue();
        await stream.Received(2).DescribeAsync();
    }

    [Fact]
    public async Task A_request_that_cannot_be_read_stays_unconfirmed_after_the_longest_wait()
    {
        stream.DescribeAsync().Returns(new TaskCompletionSource<QuoteStreamView>().Task);
        var confirmation = ConfirmedAsync(Unconfirmed);

        clock.Advance(AcceptanceConfirmation.LongestWait);
        clock.Advance(Pause);

        (await confirmation.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).ShouldBe(Unconfirmed);
        await stream.Received(1).DescribeAsync();
    }

    [Fact]
    public async Task A_second_reading_waits_only_for_what_is_left_of_the_longest_wait()
    {
        stream.DescribeAsync().Returns(_ => throw new IOException("being reloaded"), _ => new TaskCompletionSource<QuoteStreamView>().Task);
        var confirmation = ConfirmedAsync(Unconfirmed);

        clock.Advance(Pause);
        clock.Advance(AcceptanceConfirmation.LongestWait - Pause);
        clock.Advance(Pause);

        (await confirmation.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).ShouldBe(Unconfirmed);
        await stream.Received(2).DescribeAsync();
    }

    [Fact]
    public async Task Nothing_is_read_once_the_longest_wait_is_over()
    {
        stream.DescribeAsync().Returns<QuoteStreamView>(_ =>
        {
            clock.Advance(AcceptanceConfirmation.LongestWait - Pause);
            throw new IOException("being reloaded");
        });
        var confirmation = ConfirmedAsync(Unconfirmed);

        clock.Advance(Pause);

        (await confirmation.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).ShouldBe(Unconfirmed);
        await stream.Received(1).DescribeAsync();
    }
}

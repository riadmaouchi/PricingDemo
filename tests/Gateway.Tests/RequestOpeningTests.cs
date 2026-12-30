using Gateway.QuoteRequests;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Quoting.Contracts;

namespace Gateway.Tests;

public sealed class RequestOpeningTests
{
    private static readonly StreamRequest Request = new("client-1", Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, "Call", 1m);

    private readonly IQuoteStreamGrain stream = Substitute.For<IQuoteStreamGrain>();

    private static QuoteStreamView Opened() =>
        new(Guid.NewGuid(), "client-1", Request.OptionId, "BTC", Request.ExpiryDate, 60_000m, "Call", 1m, "Streaming", "Automatic", 1, 0, null, null, 0, null, 0, 5m, DateTimeOffset.UnixEpoch, null, null, 0, 0, null, null, null, [], "Call", []);

    public static TheoryData<Exception> CutsOfTheStore =>
    [
        new InvalidOperationException("Reading is not allowed after reader was completed."),
        new TaskCanceledException(),
    ];

    [Theory]
    [MemberData(nameof(CutsOfTheStore), DisableDiscoveryEnumeration = true)]
    public async Task A_request_whose_journal_was_cut_while_it_was_read_is_opened_by_a_second_try(Exception cut)
    {
        var opened = Opened();
        stream.OpenAsync(Request).Returns(_ => throw cut, _ => opened);

        (await stream.OpenDespiteAnInterruptionAsync(Request)).ShouldBe(opened);

        await stream.Received(2).OpenAsync(Request);
    }

    [Fact]
    public async Task A_second_interruption_reaches_the_client()
    {
        stream.OpenAsync(Request).ThrowsAsync(new InvalidOperationException("still cut"));

        await Should.ThrowAsync<InvalidOperationException>(() => stream.OpenDespiteAnInterruptionAsync(Request));

        await stream.Received(2).OpenAsync(Request);
    }

    [Fact]
    public async Task A_request_that_was_never_recorded_is_unavailable_and_keeps_its_cause()
    {
        var cut = new IOException("journal behind");
        stream.OpenAsync(Request).Returns<QuoteStreamView>(_ => throw cut, _ => null!);

        (await Should.ThrowAsync<QuoteStreamUnavailableException>(() => stream.OpenDespiteAnInterruptionAsync(Request))).InnerException.ShouldBe(cut);
    }

    public static TheoryData<Exception> AnswersOfTheDesk =>
    [
        new QuoteRequestRefusedException("DeskHalted"),
        new QuoteStreamUnavailableException(),
        new ArgumentOutOfRangeException(paramName: null, message: "A stream is requested for a positive quantity."),
        new TimeoutException(),
    ];

    [Theory]
    [MemberData(nameof(AnswersOfTheDesk), DisableDiscoveryEnumeration = true)]
    public async Task An_answer_of_the_desk_or_a_silo_that_does_not_answer_is_never_asked_again(Exception answer)
    {
        stream.OpenAsync(Request).ThrowsAsync(answer);

        (await Should.ThrowAsync<Exception>(() => stream.OpenDespiteAnInterruptionAsync(Request))).ShouldBeOfType(answer.GetType());

        await stream.Received(1).OpenAsync(Request);
    }
}

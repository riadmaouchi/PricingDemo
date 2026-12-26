using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Quoting.Contracts;
using TraderAgent.Adapters.Actions;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Tests;

public sealed class DeskControlsTests
{
    private const string Author = "ada (assistant)";

    private static readonly Guid Id = Guid.Parse("0199a000-0000-7000-8000-000000000007");
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    private readonly IQuoteStreamGrain request = Substitute.For<IQuoteStreamGrain>();
    private readonly IQuoteBlotterGrain blotter = Substitute.For<IQuoteBlotterGrain>();
    private readonly DeskControls controls;

    public DeskControlsTests()
    {
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IQuoteStreamGrain>(Id).Returns(request);
        grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).Returns(blotter);
        request.DescribeAsync().Returns(View("Automatic", "Pull", "AdjustAutomaticPricing"));
        controls = new DeskControls(grains);
    }

    private static QuoteStreamView View(string mode, params string[] actions) =>
        new(
            Id, "client-7", Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 50_000, "Call", 2, "Streaming", mode, 3, -2, 1_200, 1_210, 9,
            Now.AddSeconds(2), 1_205.5, 5, Now.AddMinutes(5), null, null, 0, 1, 1_195, 1_215, null,
            [new QuoteStreamDecision(Now, "client-7", "Opened", ""), new QuoteStreamDecision(Now, "ada", "Skewed", "")],
            "", [], 0.5, TraderActions: actions);

    private Task<bool> RunAsync(DeskAction action, decimal? value = null, Guid? requestId = null) =>
        controls.RunAsync(new ProposedAction(action, requestId ?? (action == DeskAction.HaltDesk ? null : Id), value, 1, 2, "venue down"), Author);

    [Fact]
    public async Task A_request_is_described_by_its_decisions_and_what_a_trader_may_do_with_it_now()
    {
        (await controls.DescribeRequestAsync(Id)).ShouldBe(new ControlledRequest(2, true, 3, 0.5, CanBePulled: true, CanBeResumed: false, CanBePriced: true));

        request.DescribeAsync().Returns(View("Manual", "Resume"));
        (await controls.DescribeRequestAsync(Id)).ShouldBe(new ControlledRequest(2, false, 3, 0.5, CanBePulled: false, CanBeResumed: true, CanBePriced: false));

        request.DescribeAsync().ThrowsAsync(new QuoteStreamUnavailableException());
        (await controls.DescribeRequestAsync(Id)).ShouldBeNull();
    }

    [Fact]
    public async Task Each_action_runs_through_the_call_behind_the_button_of_the_trader()
    {
        (await RunAsync(DeskAction.PullPrice)).ShouldBeTrue();
        (await RunAsync(DeskAction.ResumePrice)).ShouldBeTrue();
        (await RunAsync(DeskAction.WidenSpread, 5)).ShouldBeTrue();
        (await RunAsync(DeskAction.NarrowSpread, 1)).ShouldBeTrue();
        (await RunAsync(DeskAction.ShiftVolatility, -1.5m)).ShouldBeTrue();
        (await RunAsync(DeskAction.HaltDesk)).ShouldBeTrue();

        await request.Received(1).PullAsync(Author);
        await request.Received(1).ResumeAsync(Author);
        await request.Received(1).AdjustAutomaticPricingAsync(5, -2, Author);
        await request.Received(1).AdjustAutomaticPricingAsync(1, -2, Author);
        await request.Received(1).ShiftVolatilityAsync(-1.5, Author);
        await blotter.Received(1).HaltQuotingAsync("venue down", Author);
    }

    [Fact]
    public async Task A_refusal_of_the_desk_or_an_action_without_its_value_is_told_and_never_thrown()
    {
        request.PullAsync(Author).ThrowsAsync(new QuoteStreamUnavailableException());

        (await RunAsync(DeskAction.PullPrice)).ShouldBeFalse();
        (await RunAsync(DeskAction.WidenSpread)).ShouldBeFalse();
    }

    [Fact]
    public async Task The_desk_tells_whether_it_is_halted()
    {
        blotter.DescribeDeskAsync().Returns(new DeskQuotingStatus(true, Now, "ada", "pause"));

        (await controls.IsDeskHaltedAsync()).ShouldBeTrue();
    }
}

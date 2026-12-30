namespace Quoting.Entities.Tests;

public sealed class RequestActionsTests
{
    private static readonly RequestSituation Streaming = new(QuoteStreamStatus.Streaming, HasExecutableQuote: true, IsPackage: false, IsDeskHalted: false);

    [Fact]
    public void A_client_hits_a_streaming_price_while_the_desk_quotes_and_cancels_while_the_request_is_open()
    {
        RequestActions.AllowedTo(RequestReader.Client, Streaming).ShouldBe([RequestAction.Hit, RequestAction.Cancel]);
        RequestActions.AllowedTo(RequestReader.Client, Streaming with { HasExecutableQuote = false }).ShouldBe([RequestAction.Cancel]);
        RequestActions.AllowedTo(RequestReader.Client, Streaming with { IsDeskHalted = true }).ShouldBe([RequestAction.Cancel]);
        RequestActions.AllowedTo(RequestReader.Client, Streaming with { Status = QuoteStreamStatus.Pulled }).ShouldBe([RequestAction.Cancel]);
    }

    [Theory]
    [InlineData(QuoteStreamStatus.Cancelled)]
    [InlineData(QuoteStreamStatus.Expired)]
    [InlineData(QuoteStreamStatus.Rejected)]
    public void A_client_asks_again_on_a_request_settled_without_a_trade(QuoteStreamStatus status) =>
        RequestActions.AllowedTo(RequestReader.Client, Streaming with { Status = status }).ShouldBe([RequestAction.AskAgain]);

    [Fact]
    public void A_traded_request_offers_the_client_nothing_more_and_a_settled_one_nothing_to_the_trader()
    {
        RequestActions.AllowedTo(RequestReader.Client, Streaming with { Status = QuoteStreamStatus.Accepted }).ShouldBeEmpty();
        foreach (var status in new[] { QuoteStreamStatus.Accepted, QuoteStreamStatus.Cancelled, QuoteStreamStatus.Expired, QuoteStreamStatus.Rejected })
        {
            RequestActions.AllowedTo(RequestReader.Trader, Streaming with { Status = status }).ShouldBeEmpty();
        }
    }

    [Fact]
    public void A_trader_prices_shifts_pulls_and_rejects_a_streaming_request_and_prices_a_package_leg_by_leg()
    {
        RequestActions.AllowedTo(RequestReader.Trader, Streaming).ShouldBe(
        [
            RequestAction.AdjustAutomaticPricing,
            RequestAction.PriceManually,
            RequestAction.ShiftVolatility,
            RequestAction.Pull,
            RequestAction.Reject,
            RequestAction.Assign,
        ]);
        RequestActions.AllowedTo(RequestReader.Trader, Streaming with { IsPackage = true }).ShouldContain(RequestAction.PriceByLeg);
    }

    [Fact]
    public void A_trader_resumes_a_pulled_request_unless_the_desk_is_halted()
    {
        var pulled = Streaming with { Status = QuoteStreamStatus.Pulled };

        RequestActions.AllowedTo(RequestReader.Trader, pulled).ShouldContain(RequestAction.Resume);
        RequestActions.AllowedTo(RequestReader.Trader, pulled).ShouldNotContain(RequestAction.Pull);
        RequestActions.AllowedTo(RequestReader.Trader, pulled with { IsDeskHalted = true }).ShouldNotContain(RequestAction.Resume);
        RequestActions.AllowedTo(RequestReader.Trader, pulled with { IsDeskHalted = true }).ShouldContain(RequestAction.Reject);
    }
}

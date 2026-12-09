namespace Quoting.Entities.Tests;

public sealed class ListedTermsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 15, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption DeclaredCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, QuotedRight.Call);

    private static QuoteStream Stream(QuotedOption option) =>
        new(Guid.NewGuid(), "client-1", option, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

    [Fact]
    public void A_request_whose_option_is_listed_as_declared_keeps_streaming()
    {
        var stream = Stream(DeclaredCall);

        stream.RejectUnlessListedAs(DeclaredCall.OptionId, new ListedTerms(QuotedRight.Call, 60_000), Now).ShouldBeFalse();

        stream.Status.ShouldBe(QuoteStreamStatus.Streaming);
    }

    [Fact]
    public void A_request_declaring_another_right_or_strike_than_the_listing_is_rejected_with_the_listed_terms()
    {
        var put = Stream(DeclaredCall);
        var otherStrike = Stream(DeclaredCall);

        put.RejectUnlessListedAs(DeclaredCall.OptionId, new ListedTerms(QuotedRight.Put, 60_000), Now).ShouldBeTrue();
        otherStrike.RejectUnlessListedAs(DeclaredCall.OptionId, new ListedTerms(QuotedRight.Call, 1), Now).ShouldBeTrue();

        (put.Status, put.RejectionReason).ShouldBe((QuoteStreamStatus.Rejected, "the option is listed as Put 60000"));
        otherStrike.RejectionReason.ShouldBe("the option is listed as Call 1");
        put.Decisions[^1].DecidedBy.ShouldBe(QuoteStream.Desk);
    }

    [Fact]
    public void A_request_on_an_option_its_chain_does_not_list_is_rejected()
    {
        var stream = Stream(DeclaredCall);

        stream.RejectUnlessListedAs(DeclaredCall.OptionId, null, Now).ShouldBeTrue();

        stream.RejectionReason.ShouldBe(QuoteStream.NotListedOnItsChain);
    }

    [Fact]
    public void Terms_of_an_option_outside_the_request_are_ignored()
    {
        var stream = Stream(DeclaredCall);

        stream.RejectUnlessListedAs(Guid.NewGuid(), null, Now).ShouldBeFalse();

        stream.Status.ShouldBe(QuoteStreamStatus.Streaming);
    }

    [Fact]
    public void A_fractional_strike_matches_the_double_the_chain_carries()
    {
        var dogeCall = DeclaredCall with { UnderlyingSymbol = "DOGE", Strike = 0.175m };

        new ListedTerms(QuotedRight.Call, 0.175).Describes(dogeCall).ShouldBeTrue();
        new ListedTerms(QuotedRight.Call, 0.175).ToString().ShouldBe("Call 0.175");
        new ListedTerms(QuotedRight.Call, 0.18).Describes(dogeCall).ShouldBeFalse();
        new ListedTerms(QuotedRight.Call, 60_000.5).Describes(DeclaredCall).ShouldBeFalse();
    }
}

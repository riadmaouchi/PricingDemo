using System.Security.Claims;
using Gateway.Authentication;
using Gateway.QuoteRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Quoting.Contracts;

namespace Gateway.Tests;

public sealed class QuoteRequestHubTests
{
    private static readonly Guid RequestId = Guid.NewGuid();
    private readonly IGrainFactory grainFactory = Substitute.For<IGrainFactory>();
    private readonly IQuoteStreamGrain stream = Substitute.For<IQuoteStreamGrain>();
    private readonly FakeTimeProvider clock = new(DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000));

    public QuoteRequestHubTests()
    {
        grainFactory.GetGrain<IQuoteStreamGrain>(Arg.Any<Guid>(), Arg.Any<string?>()).Returns(stream);
        stream.DescribeAsync().Returns(ViewRequestedBy("client-1"));
    }

    private static QuoteStreamView ViewRequestedBy(string clientId) =>
        new(RequestId, clientId, Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, "Call", 10m, "Streaming", "Automatic", 2, 0,
            3_590m, 3_615m, 1, TestClock.Current.GetUtcNow().AddSeconds(2), 3_601.3, 5m, TestClock.Current.GetUtcNow().AddMinutes(2), null, null, 2, 1, 3_600m, null,
            null, [new QuoteStreamDecision(DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000), clientId, "Requested", "BTC 2026-12-25 60000 Call x 10")], "Option", []);

    private QuoteRequestHub HubSignedInAs(string? subject, string? username = null, string? name = null)
    {
        var context = Substitute.For<HubCallerContext>();
        Claim[] claims =
        [
            .. subject is null ? [] : new[] { new Claim("sub", subject) },
            .. username is null ? [] : new[] { new Claim("preferred_username", username) },
            .. name is null ? [] : new[] { new Claim("name", name) },
        ];
        context.User.Returns(new ClaimsPrincipal(new ClaimsIdentity(claims, "cookie")));
        return new QuoteRequestHub(grainFactory, Microsoft.Extensions.Options.Options.Create(new ClientSiteOptions { ShowsVenueQuotes = true }), clock) { Context = context };
    }

    [Fact]
    public void A_client_sees_its_prices_and_what_happened_to_its_request_never_how_the_desk_priced_it()
    {
        var at = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000);
        var view = ViewRequestedBy("client-1") with
        {
            Mode = "Manual",
            HalfSpreadInTicks = 3,
            SkewInTicks = -2,
            Decisions =
            [
                new QuoteStreamDecision(at, "client-1", "Requested", "BTC 2026-12-25 60000 Call x 10"),
                new QuoteStreamDecision(at, "alice", "AutomaticPricingAdjusted", "half spread 3 t, skew -2 t"),
                new QuoteStreamDecision(at, "alice", "VolatilityShifted", "volatility +2.0 pts"),
                new QuoteStreamDecision(at, "alice", "PricedManually", "bid 3590 ask 3615"),
                new QuoteStreamDecision(at, "alice", "Pulled", "pulled"),
                new QuoteStreamDecision(at, "desk", "Restored", "quoting again after an interruption"),
                new QuoteStreamDecision(at, "alice", "Rejected", "too large"),
            ],
        };

        var message = view.ToClientMessage(showsVenueQuotes: true);

        (message.TheoreticalValue, message.HalfSpreadInTicks, message.SkewInTicks, message.Mode).ShouldBe((0.0, 0, 0, "Automatic"));
        (message.Bid, message.Ask, message.ScreenBid, message.SizeTicksOnBid).ShouldBe(("3590", "3615", "3600", 2));
        message.DeskPricing.ShouldBeNull();
        message.Decisions.Select(decision => (decision.DecidedBy, decision.Kind)).ShouldBe([("client-1", "Requested"), ("desk", "Pulled"), ("desk", "Rejected")]);
        message.Decisions[^1].Detail.ShouldBe("too large");
        view.ToDeskMessage().Decisions.Length.ShouldBe(7);
    }

    [Theory]
    [InlineData("Requested")]
    [InlineData("Pulled")]
    [InlineData("Resumed")]
    [InlineData("Rejected")]
    [InlineData("HitRefused")]
    [InlineData("Traded")]
    [InlineData("Cancelled")]
    [InlineData("Expired")]
    public void A_client_sees_every_decision_on_its_own_request_that_concerns_it(string kind)
    {
        var view = ViewRequestedBy("client-1") with { Decisions = [new QuoteStreamDecision(DateTimeOffset.UnixEpoch, "alice", kind, "detail")] };

        view.ToClientMessage(showsVenueQuotes: true).Decisions.ShouldHaveSingleItem().Kind.ShouldBe(kind);
    }

    [Fact]
    public void Without_a_redistribution_licence_a_client_never_sees_the_screen_its_price_is_made_against()
    {
        var message = ViewRequestedBy("client-1").ToClientMessage(showsVenueQuotes: false);

        (message.ScreenBid, message.ScreenAsk, message.SizeTicksOnBid, message.SizeTicksOnAsk).ShouldBe((null, null, 0, 0));
        (message.Bid, message.Ask).ShouldBe(("3590", "3615"));
    }

    [Fact]
    public void Only_the_trader_blotter_receives_what_a_request_was_priced_with()
    {
        var view = ViewRequestedBy("client-1") with
        {
            VolatilityShift = 2,
            PricedWith = [new LegPricingView(Guid.NewGuid(), 3_621.3, 0.52, 1_000, 60_400, 60_000, 7, "Smile", null)],
        };

        var clientMessage = view.ToMessage();
        var deskMessage = view.ToDeskMessage();

        clientMessage.DeskPricing.ShouldBeNull();
        var deskPricing = deskMessage.DeskPricing.ShouldNotBeNull();
        deskPricing.VolatilityShift.ShouldBe(2);
        deskPricing.PricedWith.ShouldHaveSingleItem().ShouldBe(
            new LegPricingMessage(view.PricedWith[0].OptionId.ToString(), 3_621.3, 0.52, 1_000, 60_400, 60_000, 7, "Smile", "Parameters"));
        (view with { PricedWith = null }).ToDeskMessage().DeskPricing.ShouldNotBeNull().PricedWith.ShouldBeEmpty();
        (view with { PricedWith = [view.PricedWith[0] with { Forward = double.NaN }] }).ToDeskMessage().DeskPricing!.PricedWith[0].Forward.ShouldBe(0);
    }

    [Fact]
    public async Task A_stream_is_requested_on_behalf_of_the_signed_in_client()
    {
        var optionId = Guid.NewGuid();
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(ViewRequestedBy("client-1"));

        await HubSignedInAs("client-1").RequestStream(optionId, "btc", "2026-12-25", "60000", "Call", "10.5", false);

        await stream.Received(1).OpenAsync(new StreamRequest("client-1", optionId, "btc", new DateOnly(2026, 12, 25), 60_000m, "Call", 10.5m));
    }

    [Fact]
    public async Task A_strategy_is_requested_with_its_legs_on_behalf_of_the_signed_in_client()
    {
        var (bought, sold) = (Guid.NewGuid(), Guid.NewGuid());
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(ViewRequestedBy("client-1"));

        await HubSignedInAs("client-1").RequestStrategy("Call spread", "btc", "2026-12-25", [new(bought, "60000", "Call", 1, "Buy"), new(sold, "65000", "Call", 1, "Sell")], "2", false);

        await stream.Received(1).OpenAsync(Arg.Is<StreamRequest>(request =>
            request.ClientId == "client-1" && request.StrategyName == "Call spread" && request.Quantity == 2m && request.OptionId == bought
            && request.Legs!.SequenceEqual(new StrategyLegRequest[] { new(bought, 60_000m, "Call", 1, "Buy"), new(sold, 65_000m, "Call", 1, "Sell") })));
    }

    [Fact]
    public async Task A_client_asks_for_the_delta_of_an_option_or_a_package_to_be_hedged()
    {
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(ViewRequestedBy("client-1"));

        await HubSignedInAs("client-1").RequestStream(Guid.NewGuid(), "BTC", "2026-12-25", "60000", "Call", "1", true);
        await HubSignedInAs("client-1").RequestStrategy("Call spread", "BTC", "2026-12-25", [new(Guid.NewGuid(), "60000", "Call", 1, "Buy"), new(Guid.NewGuid(), "65000", "Call", 1, "Sell")], "1", true);

        await stream.Received(2).OpenAsync(Arg.Is<StreamRequest>(request => request.HedgesDelta));
    }

    [Theory]
    [InlineData("Acme Capital", "acme", "Acme Capital")]
    [InlineData(null, "acme", "acme")]
    [InlineData("", "acme", "acme")]
    [InlineData(null, null, null)]
    public async Task A_request_carries_the_name_the_client_signed_in_with(string? name, string? username, string? expected)
    {
        var option = Guid.NewGuid();
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(ViewRequestedBy("client-1"));

        await HubSignedInAs("client-1", username, name).RequestStream(option, "BTC", "2026-12-25", "60000", "Call", "1", false);
        await HubSignedInAs("client-1", username, name).RequestStrategy("Call spread", "BTC", "2026-12-25", [new(option, "60000", "Call", 1, "Buy"), new(Guid.NewGuid(), "65000", "Call", 1, "Sell")], "1", false);

        await stream.Received(2).OpenAsync(Arg.Is<StreamRequest>(request => request.ClientName == expected));
    }

    [Fact]
    public async Task A_calendar_spread_carries_the_expiry_of_each_leg()
    {
        var (near, far) = (Guid.NewGuid(), Guid.NewGuid());
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(ViewRequestedBy("client-1"));

        await HubSignedInAs("client-1").RequestStrategy("Calendar", "BTC", "2026-12-25", [new(near, "60000", "Call", 1, "Sell", "2026-12-25"), new(far, "60000", "Call", 1, "Buy", "2027-01-29")], "1", false);

        await stream.Received(1).OpenAsync(Arg.Is<StreamRequest>(request =>
            request.Legs!.Select(leg => leg.ExpiryDate).SequenceEqual(new DateOnly?[] { new DateOnly(2026, 12, 25), new DateOnly(2027, 1, 29) })));
    }

    [Fact]
    public async Task A_leg_expiry_that_is_not_a_date_is_refused()
    {
        await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1").RequestStrategy("Calendar", "BTC", "2026-12-25", [new(Guid.NewGuid(), "60000", "Call", 1, "Sell"), new(Guid.NewGuid(), "60000", "Call", 1, "Buy", "29/01/2027")], "1", false));

        await stream.DidNotReceive().OpenAsync(Arg.Any<StreamRequest>());
    }

    [Theory]
    [InlineData("25/12/2026", "Call", "Buy", 2)]
    [InlineData("2026-12-25", "Straddle", "Buy", 2)]
    [InlineData("2026-12-25", "Call", "Hold", 2)]
    [InlineData("2026-12-25", "Call", "Buy", 1)]
    [InlineData("2026-12-25", "Call", "Buy", 5)]
    public async Task A_malformed_strategy_is_refused_before_reaching_the_desk(string expiryDate, string right, string direction, int legCount)
    {
        StrategyLegMessage[] legs = [.. Enumerable.Range(0, legCount).Select(index => new StrategyLegMessage(Guid.NewGuid(), (60_000 + (index * 5_000)).ToString(System.Globalization.CultureInfo.InvariantCulture), right, 1, direction))];

        await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1").RequestStrategy("Spread", "BTC", expiryDate, legs, "1", false));

        await stream.DidNotReceive().OpenAsync(Arg.Any<StreamRequest>());
    }

    [Theory]
    [InlineData("25/12/2026", "Call", "Buy", 2, "Expiry date must be formatted as yyyy-MM-dd.")]
    [InlineData("2026-12-25", "Call", "Buy", 5, "A strategy has between 2 and 4 legs.")]
    [InlineData("2026-12-25", "Straddle", "Buy", 2, "Each leg is a Call or a Put, bought or sold.")]
    public async Task A_malformed_strategy_is_refused_with_what_is_expected(string expiryDate, string right, string direction, int legCount, string refusal)
    {
        StrategyLegMessage[] legs = [.. Enumerable.Range(0, legCount).Select(index => new StrategyLegMessage(Guid.NewGuid(), (60_000 + (index * 5_000)).ToString(System.Globalization.CultureInfo.InvariantCulture), right, 1, direction))];

        (await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1").RequestStrategy("Spread", "BTC", expiryDate, legs, "1", false))).Message.ShouldBe(refusal);
    }

    [Fact]
    public async Task A_four_leg_strategy_reaches_the_desk_and_one_bad_leg_among_good_ones_is_refused()
    {
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(ViewRequestedBy("client-1"));
        StrategyLegMessage[] condor =
        [
            new(Guid.NewGuid(), "55000", "Put", 1, "Buy"),
            new(Guid.NewGuid(), "58000", "Put", 1, "Sell"),
            new(Guid.NewGuid(), "62000", "Call", 1, "Sell"),
            new(Guid.NewGuid(), "65000", "Call", 1, "Buy"),
        ];

        await HubSignedInAs("client-1").RequestStrategy("Iron condor", "BTC", "2026-12-25", condor, "1", false);
        (await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1").RequestStrategy("Iron condor", "BTC", "2026-12-25", [.. condor[..3], condor[3] with { Direction = "Hold" }], "1", false)))
            .Message.ShouldBe("Each leg is a Call or a Put, bought or sold.");
        (await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1").RequestStrategy("Calendar", "BTC", "2026-12-25", [condor[0], condor[1] with { ExpiryDate = "29/01/2027" }], "1", false)))
            .Message.ShouldBe("Leg expiry dates must be formatted as yyyy-MM-dd.");

        await stream.Received(1).OpenAsync(Arg.Is<StreamRequest>(request => request.Legs!.Length == 4));
    }

    [Theory]
    [InlineData("25/12/2026", "Call", "10", "Expiry date must be formatted as yyyy-MM-dd.")]
    [InlineData("2026-12-25", "Straddle", "10", "Right must be Call or Put.")]
    [InlineData("2026-12-25", "Call", "ten", "ten is not an amount written with a decimal point.")]
    public async Task A_malformed_request_is_refused_with_what_is_expected(string expiryDate, string right, string quantity, string refusal) =>
        (await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1").RequestStream(Guid.NewGuid(), "BTC", expiryDate, "60000", right, quantity, false))).Message.ShouldBe(refusal);

    [Fact]
    public async Task Both_rights_reach_the_desk()
    {
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(ViewRequestedBy("client-1"));
        await HubSignedInAs("client-1").RequestStream(Guid.NewGuid(), "BTC", "2026-12-25", "60000", "Call", "10", false);
        await HubSignedInAs("client-1").RequestStream(Guid.NewGuid(), "BTC", "2026-12-25", "60000", "Put", "10", false);

        await stream.Received(2).OpenAsync(Arg.Any<StreamRequest>());
    }

    [Fact]
    public async Task The_requesting_client_cancels_and_watches_its_stream()
    {
        stream.WatchAsync(Arg.Any<CancellationToken>()).Returns(new[] { ViewRequestedBy("client-1") }.ToAsyncEnumerable());
        var hub = HubSignedInAs("client-1");

        await hub.Cancel(RequestId);
        var watched = new List<QuoteStreamMessage>();
        await foreach (var message in hub.WatchStream(RequestId, TestContext.Current.CancellationToken))
        {
            watched.Add(message);
            break;
        }

        await stream.Received(1).CancelAsync();
        watched.ShouldHaveSingleItem().RequestId.ShouldBe(RequestId.ToString());
    }

    [Fact]
    public async Task Another_client_is_told_the_stream_is_not_theirs() =>
        (await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-2").Cancel(RequestId))).Message.ShouldBe("This stream was requested by another client.");

    [Fact]
    public async Task A_user_without_subject_is_told_so() =>
        (await Should.ThrowAsync<HubException>(() => HubSignedInAs(null).RequestStream(Guid.NewGuid(), "BTC", "2026-12-25", "60000", "Call", "10", false))).Message.ShouldBe("The signed-in user has no subject.");

    [Theory]
    [InlineData("25/12/2026", "Call", "10")]
    [InlineData("2026-12-25", "Straddle", "10")]
    [InlineData("2026-12-25", "Call", "10,5")]
    [InlineData("2026-12-25", "Call", "ten")]
    public async Task A_malformed_request_is_refused_before_reaching_the_desk(string expiryDate, string right, string quantity)
    {
        await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1").RequestStream(Guid.NewGuid(), "BTC", expiryDate, "60000", right, quantity, false));

        await stream.DidNotReceive().OpenAsync(Arg.Any<StreamRequest>());
    }

    [Fact]
    public async Task A_quantity_the_desk_refuses_is_reported_readably()
    {
        stream.OpenAsync(Arg.Any<StreamRequest>()).ThrowsAsync(new ArgumentOutOfRangeException(paramName: null, message: "A stream is requested for a quantity between 0 and 1000."));

        var refusal = await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1").RequestStream(Guid.NewGuid(), "BTC", "2026-12-25", "60000", "Call", "5000", false));

        refusal.Message.ShouldContain("between 0 and 1000");
    }

    [Fact]
    public async Task The_requesting_client_accepts_its_stream()
    {
        stream.AcceptAsync(1, "Buy", 3_615.5m).Returns(new AcceptanceOutcome(true, null, Guid.NewGuid(), 3_615m));

        var outcome = await HubSignedInAs("client-1").Accept(RequestId, 1, "Buy", "3615.5");

        outcome.Price.ShouldBe("3615");
    }

    [Fact]
    public async Task A_client_is_told_what_became_of_a_trade_the_store_did_not_confirm()
    {
        var unconfirmed = new AcceptanceOutcome(false, AcceptanceOutcome.Unconfirmed, null, null);
        stream.AcceptAsync(1, "Buy", 3_615m).Returns(unconfirmed);
        stream.AcceptPartAsync(1, "Buy", 3_615m, 2.5m).Returns(unconfirmed);
        var hub = HubSignedInAs("client-1");

        var whole = await hub.Accept(RequestId, 1, "Buy", "3615");
        var part = await hub.AcceptPart(RequestId, 1, "Buy", "3615", "2.5");

        (whole.Rejection, part.Rejection).ShouldBe((AcceptanceOutcome.NotRecorded, AcceptanceOutcome.NotRecorded));
    }

    [Fact]
    public async Task A_refusal_offers_the_quantity_the_desk_accepts_and_the_client_hits_that_part()
    {
        stream.AcceptAsync(1, "Buy", 3_615m).Returns(new AcceptanceOutcome(false, "PremiumTooLarge", null, null, 2.5m));
        stream.AcceptPartAsync(1, "Buy", 3_615m, 2.5m).Returns(new AcceptanceOutcome(true, null, Guid.NewGuid(), 3_615m));
        var hub = HubSignedInAs("client-1");

        var refused = await hub.Accept(RequestId, 1, "Buy", "3615");
        var part = await hub.AcceptPart(RequestId, 1, "Buy", "3615", "2.5");

        (refused.IsAccepted, refused.Rejection, refused.AcceptableQuantity).ShouldBe((false, "PremiumTooLarge", "2.5"));
        (part.IsAccepted, part.Price, part.AcceptableQuantity).ShouldBe((true, "3615", null));
        await Should.ThrowAsync<HubException>(() => hub.AcceptPart(RequestId, 1, "Buy", "3615", "two"));
        await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-2").AcceptPart(RequestId, 1, "Buy", "3615", "2.5"));
        await stream.Received(1).AcceptPartAsync(Arg.Any<long>(), Arg.Any<string>(), Arg.Any<decimal?>(), Arg.Any<decimal>());
    }

    [Fact]
    public async Task Another_client_can_neither_accept_cancel_nor_watch_the_stream()
    {
        var hub = HubSignedInAs("client-2");

        await Should.ThrowAsync<HubException>(() => hub.Accept(RequestId, 1, "Buy", null));
        await Should.ThrowAsync<HubException>(() => hub.Cancel(RequestId));
        await Should.ThrowAsync<HubException>(async () =>
        {
            await foreach (var _ in hub.WatchStream(RequestId, TestContext.Current.CancellationToken))
            {
            }
        });
        await stream.DidNotReceive().AcceptAsync(Arg.Any<long>(), Arg.Any<string>(), Arg.Any<decimal?>());
        await stream.DidNotReceive().CancelAsync();
    }

    [Fact]
    public async Task A_stream_nobody_requested_is_reported_readably()
    {
        stream.DescribeAsync().ThrowsAsync(new QuoteStreamUnavailableException("none"));

        var refusal = await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1").Cancel(RequestId));

        refusal.Message.ShouldBe("This stream does not exist.");
    }

    [Fact]
    public async Task A_user_without_subject_cannot_request_a_stream() =>
        await Should.ThrowAsync<HubException>(() => HubSignedInAs(null).RequestStream(Guid.NewGuid(), "BTC", "2026-12-25", "60000", "Call", "10", false));

    [Fact]
    public async Task The_trader_prices_a_package_leg_by_leg_and_gives_every_leg_or_none()
    {
        var hub = HubSignedInAs("subject-of-ada", "ada");
        var (bought, sold) = (Guid.NewGuid(), Guid.NewGuid());

        await hub.PriceByLeg(RequestId, [new LegQuoteMessage(bought, "2980", "3020.5"), new LegQuoteMessage(sold, "1190", "1215")]);

        await stream.Received(1).PriceByLegAsync(
            Arg.Is<LegQuoteLine[]>(lines => lines.SequenceEqual(new LegQuoteLine[] { new(bought, 2_980m, 3_020.5m), new(sold, 1_190m, 1_215m) })),
            "ada");
        await Should.ThrowAsync<HubException>(() => hub.PriceByLeg(RequestId, [new LegQuoteMessage(bought, "2980", "3020")]));
        await Should.ThrowAsync<HubException>(() => hub.PriceByLeg(RequestId, [.. Enumerable.Repeat(new LegQuoteMessage(bought, "1", "2"), 5)]));
    }

    [Fact]
    public async Task The_trader_reprices_pulls_and_resumes_any_stream()
    {
        var hub = HubSignedInAs("subject-of-ada", "ada");

        await hub.AdjustAutomaticPricing(RequestId, 3, -1);
        await hub.PriceManually(RequestId, "3580.5", "");
        await hub.Pull(RequestId);
        await hub.Resume(RequestId);
        await hub.Reject(RequestId, "Size too large");

        await stream.Received(1).AdjustAutomaticPricingAsync(3, -1, "ada");
        await stream.Received(1).PriceManuallyAsync(3_580.5m, null, "ada");
        await stream.Received(1).PullAsync("ada");
        await stream.Received(1).ResumeAsync("ada");
        await stream.Received(1).RejectAsync("Size too large", "ada");
    }

    [Fact]
    public void The_desk_receives_exact_prices_and_unix_times()
    {
        var view = ViewRequestedBy("client-1") with { Bid = 3_590.25m, Ask = null, ValidUntil = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_123), TheoreticalValue = double.NaN };

        var message = view.ToMessage();

        (message.Bid, message.Ask, message.ValidUntilUnixMilliseconds).ShouldBe(("3590.25", null, 1_800_000_000_123));
        (message.ExpiryDate, message.Strike, message.Quantity, message.TickSize).ShouldBe(("2026-12-25", "60000", "10", "5"));
        message.TheoreticalValue.ShouldBe(0);
        (message.SizeTicksOnBid, message.SizeTicksOnAsk, message.ScreenBid, message.ScreenAsk).ShouldBe((2, 1, "3600", null));
        new AcceptanceOutcome(false, "StaleQuote", null, null).ToMessage().ShouldBe(new QuoteAcceptanceMessage(false, "StaleQuote", null, null));
        message.Decisions.ShouldHaveSingleItem().ShouldBe(new QuoteDecisionMessage(1_800_000_000_000, "client-1", "Requested", "BTC 2026-12-25 60000 Call x 10"));
    }

    [Fact]
    public async Task A_trader_without_username_is_recorded_by_subject()
    {
        await HubSignedInAs("subject-of-ada").Pull(RequestId);

        await stream.Received(1).PullAsync("subject-of-ada");
    }

    [Fact]
    public async Task A_trader_hedges_in_their_own_name_and_reads_the_hedges_of_the_desk()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        var executedAt = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        var line = new DeskHedgeLine(Guid.Parse("01900000-0000-7000-8000-000000000001"), "BTC", "Sell", 1.5m, 60_000.25m, "Bitstamp + Kraken", executedAt, "alice", 360.5m, [new HedgeVenueShare("Bitstamp", 1m, 60_000m, 240.25m), new HedgeVenueShare("Kraken", 0.5m, 60_000.75m, 120.25m)], new HedgeRoutingLine(2m, new HedgeVenueShare("Kraken", 2m, 59_990m, 480m), 12.5m, [new HedgeChildOrderLine("Kraken", 1m, 60_000.5m, executedAt, "PartiallyFilled", 0.5m, 60_000.75m, "halted")]));
        desk.HedgeAsync("BTC", "Sell", 1.5m, "alice").Returns(new HedgeOutcome(true, null, line));
        desk.DescribeDeskAsync().Returns(new DeskQuotingStatus(false, null, null, null, [], 0m, 5_000_000m, 250_000m, null, [line], AwaitedHedges: [new AwaitedHedgeLine(line.HedgeId, "ETH", "Buy", 4.5m)]));
        var hub = HubSignedInAs("sub-1", "alice");

        var outcome = await hub.Hedge("BTC", "Sell", "1.5");
        var status = await hub.DescribeDesk();

        HedgeVenueShareMessage[] shares = [new("Bitstamp", "1", "60000", "240.25"), new("Kraken", "0.5", "60000.75", "120.25")];
        var expected = new DeskHedgeMessage("01900000-0000-7000-8000-000000000001", "BTC", "Sell", "1.5", "60000.25", "Bitstamp + Kraken", executedAt.ToUnixTimeMilliseconds(), "alice", "360.5", shares, new HedgeRoutingMessage("2", new HedgeVenueShareMessage("Kraken", "2", "59990", "480"), "12.5", [new HedgeChildOrderMessage("Kraken", "1", "60000.5", executedAt.ToUnixTimeMilliseconds(), "PartiallyFilled", "0.5", "60000.75", "halted")]));
        outcome.ShouldBeEquivalentTo(new HedgeOutcomeMessage(true, null, expected));
        status.Hedges.ShouldHaveSingleItem().ShouldBeEquivalentTo(expected);
        status.AwaitedHedges.ShouldBe([new AwaitedHedgeMessage("01900000-0000-7000-8000-000000000001", "ETH", "Buy", "4.5")]);
        await Should.ThrowAsync<HubException>(() => hub.Hedge("BTC", "Sell", "a lot"));
    }

    [Fact]
    public async Task A_trader_halts_and_resumes_quoting_in_their_own_name_and_reads_the_desk_status()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        desk.HaltQuotingAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(4);
        var haltedAt = new DateTimeOffset(2026, 11, 27, 22, 0, 0, TimeSpan.Zero);
        desk.DescribeDeskAsync().Returns(new DeskQuotingStatus(true, haltedAt, "alice", "venue outage", [new DeskUnderlyingExposure("BTC", -90_000.5m, -180m)], -180m, 5_000_000m, 250_000.5m, LargestExpiryVega: new DeskExpiryVega("BTC", new DateOnly(2026, 12, 25), -180.5m), MaximumNetVegaPerExpiry: 150_000m, LargestNearExpiryLoss: new DeskNearExpiryLoss("ETH", new DateOnly(2026, 12, 29), 1_200.5m), NearExpiryLossToWarnAt: 100_000m, LiftedHalts: [new DeskLiftedHalt(haltedAt.AddHours(-3), "alice", "stale spot", haltedAt.AddHours(-2), "bob")]));
        var hub = HubSignedInAs("sub-1", "alice");

        (await hub.HaltQuoting("venue outage")).ShouldBe(4);
        await hub.ResumeQuoting();
        var status = await hub.DescribeDesk();

        await desk.Received(1).HaltQuotingAsync("venue outage", "alice");
        await desk.Received(1).ResumeQuotingAsync("alice");
        (status.IsHalted, status.HaltedAtUnixMilliseconds, status.HaltedBy, status.Reason, status.NetVegaPerVolatilityPoint).ShouldBe((true, haltedAt.ToUnixTimeMilliseconds(), "alice", "venue outage", "-180"));
        status.Exposure.ShouldBe([new DeskExposureMessage("BTC", "-90000.5", "-180")]);
        (status.MaximumNetDollarDeltaPerUnderlying, status.MaximumNetVegaPerVolatilityPoint).ShouldBe(("5000000", "250000.5"));
        (status.LargestExpiryVega, status.MaximumNetVegaPerExpiry).ShouldBe((new DeskExpiryVegaMessage("BTC", "2026-12-25", "-180.5"), "150000"));
        (status.LargestNearExpiryLoss, status.NearExpiryLossToWarnAt).ShouldBe((new DeskNearExpiryLossMessage("ETH", "2026-12-29", "1200.5"), "100000"));
        status.LiftedHalts.ShouldBe([new DeskLiftedHaltMessage(haltedAt.AddHours(-3).ToUnixTimeMilliseconds(), "alice", "stale spot", haltedAt.AddHours(-2).ToUnixTimeMilliseconds(), "bob")]);
    }

    [Fact]
    public async Task A_raise_of_a_limit_is_asked_approved_and_ended_as_the_signed_in_trader_and_only_another_one_may_approve_it()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        var askedAt = new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);
        var waiting = new DeskLimitRaise(RequestId, "NetVega", 250_000m, 400_000.5m, "client block", "sub-1", "alice", askedAt, askedAt.AddHours(9));
        var approved = waiting with { Limit = "StressLoss", ApprovedById = "sub-2", ApprovedBy = "bob", ApprovedAt = askedAt };
        desk.DescribeDeskAsync().Returns(new DeskQuotingStatus(false, null, null, null, LimitRaises: [waiting, approved]));
        desk.AskLimitRaiseAsync("NetVega", 400_000.5m, "client block", "sub-1", "alice").Returns("AlreadyAsked");
        desk.ApproveLimitRaiseAsync(RequestId, "sub-1", "alice").Returns("SameTrader");
        desk.EndLimitRaiseAsync(RequestId, "alice").Returns("NoLongerAsked");
        var alice = HubSignedInAs("sub-1", "alice");

        (await alice.AskLimitRaise("NetVega", "400000.5", "client block")).ShouldBe("AlreadyAsked");
        (await alice.ApproveLimitRaise(RequestId)).ShouldBe("SameTrader");
        (await alice.EndLimitRaise(RequestId)).ShouldBe("NoLongerAsked");
        await Should.ThrowAsync<HubException>(() => alice.AskLimitRaise("NetVega", "a lot", "client block"));

        var shown = (await alice.DescribeDesk()).LimitRaises.ShouldNotBeNull();
        shown[0].ShouldBe(new DeskLimitRaiseMessage(RequestId.ToString(), "NetVega", "250000", "400000.5", "client block", "alice", askedAt.ToUnixTimeMilliseconds(), askedAt.AddHours(9).ToUnixTimeMilliseconds(), null, false));
        (shown[1].ApprovedBy, shown[1].MayApprove).ShouldBe(("bob", false));
        (await HubSignedInAs("sub-2", "alice").DescribeDesk()).LimitRaises.ShouldNotBeNull().Select(raise => raise.MayApprove).ShouldBe([true, false]);
    }

    [Fact]
    public async Task A_trader_takes_a_request_on_hands_it_to_a_present_colleague_and_releases_it()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        desk.DescribeDeskAsync().Returns(new DeskQuotingStatus(false, null, null, null, PresentTraders: ["alice", "bob"]));
        var hub = HubSignedInAs("sub-1", "alice");

        await hub.TakeOn(RequestId);
        await hub.HandOver(RequestId, "bob");
        await hub.Release(RequestId);
        await Should.ThrowAsync<HubException>(() => hub.HandOver(RequestId, "carol"));

        await stream.Received(1).AssignAsync("alice", "alice");
        await stream.Received(1).AssignAsync("bob", "alice");
        await stream.Received(1).AssignAsync(null, "alice");
        await stream.DidNotReceive().AssignAsync("carol", Arg.Any<string>());
        var described = await hub.DescribeDesk();
        described.PresentTraders.ShouldBe(["alice", "bob"]);
        described.SignsAs.ShouldBe("alice");
    }

    [Fact]
    public async Task A_trader_reports_presence_in_their_own_name_and_reads_when_an_absent_desk_would_halt()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        var haltAt = new DateTimeOffset(2026, 12, 20, 14, 2, 0, TimeSpan.Zero);
        desk.DescribeDeskAsync().Returns(new DeskQuotingStatus(false, null, null, null, [], 0m, 5_000_000m, 250_000m, haltAt));
        var hub = HubSignedInAs("sub-1", "alice");

        await hub.ReportPresence();
        var status = await hub.DescribeDesk();

        await desk.Received(1).ReportPresenceAsync("alice");
        status.AbsenceHaltAtUnixMilliseconds.ShouldBe(haltAt.ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task A_request_refused_by_the_desk_limits_reaches_the_client_as_a_readable_refusal()
    {
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns<QuoteStreamView>(_ => throw new QuoteRequestRefusedException("DeskHalted"));

        var refusal = await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1").RequestStream(Guid.NewGuid(), "BTC", "2026-12-25", "60000", "Call", "1", false));

        refusal.Message.ShouldBe("Refused: DeskHalted");
    }

    [Fact]
    public async Task A_trader_reads_and_sets_the_auto_pricing_rules_with_quantities_as_invariant_text()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        var changedAt = new DateTimeOffset(2026, 12, 19, 14, 0, 0, TimeSpan.Zero);
        desk.DescribeAutoPricingRulesAsync().Returns(new AutoPricingRulesView([new AutoPricingRuleLine("BTC", 12.5m, 3, -1, 2, 0.4, 0.6, "Gold")], false, "alice", changedAt, [new ClientTierLine("client-1", "Gold")]));
        desk.SetAutoPricingRulesAsync(Arg.Any<AutoPricingRuleLine[]>(), Arg.Any<string>()).Returns((string?)null);
        var hub = HubSignedInAs("sub-1", "alice");

        var described = await hub.DescribeAutoPricingRules();
        var refusal = await hub.SetAutoPricingRules([new AutoPricingRuleMessage(null, "100.5", 4, 0, 1, null, 0.1)]);
        var unreadable = await hub.SetAutoPricingRules([new AutoPricingRuleMessage(null, "many", 4, 0, 1, null, null)]);
        var missing = await hub.SetAutoPricingRules([null!]);

        described.ShouldBe(new AutoPricingRulesMessage([new AutoPricingRuleMessage("BTC", "12.5", 3, -1, 2, 0.4, 0.6, "Gold")], false, "alice", changedAt.ToUnixTimeMilliseconds(), [new ClientTierMessage("client-1", "Gold")]), new AutoPricingRulesComparer());
        refusal.ShouldBeNull();
        await desk.Received(1).SetAutoPricingRulesAsync(Arg.Is<AutoPricingRuleLine[]>(lines => lines.Single() == new AutoPricingRuleLine(null, 100.5m, 4, 0, 1, null, 0.1)), "alice");
        (unreadable, missing).ShouldBe((IQuoteBlotterGrain.InvalidAutoPricingRules, IQuoteBlotterGrain.InvalidAutoPricingRules));
    }

    [Fact]
    public async Task A_trader_places_a_client_in_a_tier_in_its_own_name()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        desk.SetClientTierAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string>()).Returns((string?)null);

        (await HubSignedInAs("sub-1", "alice").SetClientTier("client-1", "Gold")).ShouldBeNull();

        await desk.Received(1).SetClientTierAsync("client-1", "Gold", "alice");
    }

    private sealed class AutoPricingRulesComparer : IEqualityComparer<AutoPricingRulesMessage>
    {
        public bool Equals(AutoPricingRulesMessage? x, AutoPricingRulesMessage? y) =>
            x is not null && y is not null && x.Rules.SequenceEqual(y.Rules) && x.ClientTiers.SequenceEqual(y.ClientTiers)
            && (x.IsFromConfiguration, x.ChangedBy, x.ChangedAtUnixMilliseconds) == (y.IsFromConfiguration, y.ChangedBy, y.ChangedAtUnixMilliseconds);

        public int GetHashCode(AutoPricingRulesMessage obj) => obj.Rules.Length;
    }

    [Theory]
    [InlineData(nameof(QuoteRequestHub.RequestStream), DeskRoles.ClientPolicy)]
    [InlineData(nameof(QuoteRequestHub.WatchStream), DeskRoles.ClientPolicy)]
    [InlineData(nameof(QuoteRequestHub.Accept), DeskRoles.ClientPolicy)]
    [InlineData(nameof(QuoteRequestHub.Cancel), DeskRoles.ClientPolicy)]
    [InlineData(nameof(QuoteRequestHub.WatchBlotter), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.AdjustAutomaticPricing), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.PriceManually), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.PriceByLeg), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.SetClientTier), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.Hedge), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.Pull), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.Resume), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.Reject), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.HaltQuoting), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.ResumeQuoting), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.DescribeAutoPricingRules), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.SetAutoPricingRules), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.DescribeDesk), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.AskLimitRaise), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.ApproveLimitRaise), DeskRoles.TraderPolicy)]
    [InlineData(nameof(QuoteRequestHub.EndLimitRaise), DeskRoles.TraderPolicy)]
    public void Each_hub_method_requires_the_desk_role_of_its_user(string method, string policy) =>
        typeof(QuoteRequestHub).GetMethod(method)!.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>().ShouldHaveSingleItem().Policy.ShouldBe(policy);

    [Theory]
    [InlineData(DeskRoles.ClientPolicy, new[] { "client" }, true)]
    [InlineData(DeskRoles.ClientPolicy, new[] { "trader" }, false)]
    [InlineData(DeskRoles.TraderPolicy, new[] { "client", "trader" }, true)]
    [InlineData(DeskRoles.TraderPolicy, new[] { "client" }, false)]
    [InlineData(DeskRoles.TraderPolicy, new string[0], false)]
    public async Task Desk_policies_follow_the_roles_in_the_identity_token(string policy, string[] roles, bool isAllowed)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddAuthorizationBuilder().AddDeskRolePolicies();
        var authorization = services.BuildServiceProvider().GetRequiredService<IAuthorizationService>();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ada"), .. roles.Select(role => new Claim(DeskRoles.ClaimType, role))], "cookie"));

        var result = await authorization.AuthorizeAsync(user, policy);

        result.Succeeded.ShouldBe(isAllowed);
    }

    [Fact]
    public async Task A_crossed_manual_quote_is_reported_readably()
    {
        stream.PriceManuallyAsync(3_640m, 3_580m, Arg.Any<string>()).ThrowsAsync(new ArgumentException("A manual quote has positive prices and its bid below its ask."));

        var refusal = await Should.ThrowAsync<HubException>(() => HubSignedInAs("trader-1").PriceManually(RequestId, "3640", "3580"));

        refusal.Message.ShouldContain("bid below its ask");
    }

    [Fact]
    public async Task A_trader_starts_a_hedge_order_now_for_its_duration_in_the_name_of_the_trader()
    {
        var order = Substitute.For<IHedgeOrderGrain>();
        grainFactory.GetGrain<IHedgeOrderGrain>(Arg.Any<Guid>(), Arg.Any<string?>()).Returns(order);
        HedgeOrderTerms? sent = null;
        order.StartAsync(Arg.Do<HedgeOrderTerms>(terms => sent = terms)).Returns(call => HedgeOrderViewOf(call.Arg<HedgeOrderTerms>(), "Working", ["Pause", "Cancel"]));

        var message = await HubSignedInAs("trader-1", "alice").StartHedgeOrder(new HedgeOrderRequestMessage(" btc ", "Sell", "2.5", "Pov", 30, "49000.5", "0.125", "0.5"));

        sent.ShouldBe(new HedgeOrderTerms("BTC", "Sell", 2.5m, "Pov", clock.GetUtcNow(), clock.GetUtcNow().AddMinutes(30), 49_000.5m, "alice", 0.125m, 0.5m));
        message.ShownSize.ShouldBe("0.5");
        message.ParticipationRate.ShouldBe("0.125");
        (message.UnderlyingSymbol, message.Units, message.LimitPrice, message.State).ShouldBe(("BTC", "2.5", "49000.5", "Working"));
        (message.StartsAtUnixMilliseconds, message.EndsAtUnixMilliseconds).ShouldBe((1_800_000_000_000, 1_800_001_800_000));
        message.Actions.ShouldBe(["Pause", "Cancel"]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(QuoteRequestHub.LongestHedgeOrderInMinutes + 1)]
    public async Task A_hedge_order_lasts_at_least_a_minute_and_at_most_a_day(int durationInMinutes)
    {
        var refusal = await Should.ThrowAsync<HubException>(() => HubSignedInAs("trader-1", "alice").StartHedgeOrder(new HedgeOrderRequestMessage("BTC", "Sell", "1", "Twap", durationInMinutes)));

        refusal.Message.ShouldContain("duration");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(QuoteRequestHub.LongestHedgeOrderInMinutes)]
    public async Task A_hedge_order_of_one_minute_or_of_a_whole_day_is_accepted(int durationInMinutes)
    {
        var order = Substitute.For<IHedgeOrderGrain>();
        grainFactory.GetGrain<IHedgeOrderGrain>(Arg.Any<Guid>(), Arg.Any<string?>()).Returns(order);
        order.StartAsync(Arg.Any<HedgeOrderTerms>()).Returns(call => HedgeOrderViewOf(call.Arg<HedgeOrderTerms>(), "Working", []));

        var message = await HubSignedInAs("trader-1", "alice").StartHedgeOrder(new HedgeOrderRequestMessage("BTC", "Sell", "1", "Twap", durationInMinutes));

        (message.EndsAtUnixMilliseconds - message.StartsAtUnixMilliseconds).ShouldBe(durationInMinutes * 60_000L);
    }

    [Fact]
    public void A_hedge_order_refused_before_it_was_kept_shows_its_refusal_and_empty_terms()
    {
        var message = HedgeOrderMessage.Of(new HedgeOrderView(RequestId, null, "Refused", 0m, null, null, null, [], "Halted"));

        (message.UnderlyingSymbol, message.Side, message.Units, message.Strategy, message.Refusal).ShouldBe(("", "", "0", "", "Halted"));
        (message.LimitPrice, message.ParticipationRate, message.ShownSize, message.Fees).ShouldBe((null, null, null, "0"));
        message.Actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_hedge_order_with_an_unknown_side_or_strategy_is_answered_with_a_readable_error()
    {
        var order = Substitute.For<IHedgeOrderGrain>();
        grainFactory.GetGrain<IHedgeOrderGrain>(Arg.Any<Guid>(), Arg.Any<string?>()).Returns(order);
        order.StartAsync(Arg.Any<HedgeOrderTerms>()).ThrowsAsync(new ArgumentException("unknown"));

        var refusal = await Should.ThrowAsync<HubException>(() => HubSignedInAs("trader-1", "alice").StartHedgeOrder(new HedgeOrderRequestMessage("BTC", "Hold", "1", "Twap", 10)));

        refusal.Message.ShouldBe("Side Hold or strategy Twap is unknown.");
    }

    [Fact]
    public async Task The_trader_pauses_resumes_and_cancels_a_hedge_order_in_their_name()
    {
        var orderId = Guid.NewGuid();
        var order = Substitute.For<IHedgeOrderGrain>();
        grainFactory.GetGrain<IHedgeOrderGrain>(orderId, Arg.Any<string?>()).Returns(order);
        var terms = new HedgeOrderTerms("BTC", "Buy", 1m, "Vwap", clock.GetUtcNow(), clock.GetUtcNow().AddHours(1), null, "alice");
        order.PauseAsync("alice").Returns(HedgeOrderViewOf(terms, "Paused", ["Resume", "Cancel"]));
        order.ResumeAsync("alice").Returns(HedgeOrderViewOf(terms, "Working", ["Pause", "Cancel"]));
        order.CancelAsync("alice").Returns(HedgeOrderViewOf(terms, "Cancelled", []));
        var hub = HubSignedInAs("trader-1", "alice");

        (await hub.PauseHedgeOrder(orderId)).State.ShouldBe("Paused");
        (await hub.ResumeHedgeOrder(orderId)).State.ShouldBe("Working");
        (await hub.CancelHedgeOrder(orderId)).State.ShouldBe("Cancelled");
    }

    [Fact]
    public async Task The_desk_hedge_orders_are_described_in_the_order_the_desk_lists_them_without_unknown_ones()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        var newest = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        var oldest = Guid.NewGuid();
        desk.DescribeHedgeOrdersAsync().Returns([newest, unknown, oldest]);
        var terms = new HedgeOrderTerms("ETH", "Buy", 10m, "Twap", clock.GetUtcNow(), clock.GetUtcNow().AddHours(1), null, "alice");
        foreach (var (orderId, view) in new[]
        {
            (newest, HedgeOrderViewOf(terms, "Working", ["Pause", "Cancel"]) with { OrderId = newest, Filled = 2.5m, AveragePrice = 3_001.25m, ArrivalPrice = 3_000m, TimeWeightedPrice = 3_000.5m, FollowsVolumeProfile = true, Slices = [new DeskHedgeLine(Guid.NewGuid(), "ETH", "Buy", 2.5m, 3_001.25m, "simulated", DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000), "alice", 12.5m), new DeskHedgeLine(Guid.NewGuid(), "ETH", "Buy", 1m, 3_001.25m, "simulated", DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000), "alice", 0.25m)] }),
            (unknown, new HedgeOrderView(unknown, null, "Working", 0m, null, null, null, [], null)),
            (oldest, HedgeOrderViewOf(terms, "Done", []) with { OrderId = oldest }),
        })
        {
            var order = Substitute.For<IHedgeOrderGrain>();
            order.DescribeAsync().Returns(view);
            grainFactory.GetGrain<IHedgeOrderGrain>(orderId, Arg.Any<string?>()).Returns(order);
        }

        var orders = await HubSignedInAs("trader-1", "alice").DescribeHedgeOrders();

        orders.Select(order => order.OrderId).ShouldBe([newest.ToString(), oldest.ToString()]);
        (orders[0].Filled, orders[0].AveragePrice, orders[0].ArrivalPrice, orders[0].TimeWeightedPrice, orders[0].SliceCount).ShouldBe(("2.5", "3001.25", "3000", "3000.5", 2));
        orders.Select(order => order.Fees).ShouldBe(["12.75", "0"]);
        (orders[0].Strategy, orders[0].Side, orders[0].BenchmarkSource, orders[0].LimitPrice).ShouldBe(("Twap", "Buy", "OwnSamples", null));
        orders[0].ParticipationRate.ShouldBeNull();
        orders.Select(order => order.FollowsVolumeProfile).ShouldBe([true, false]);
    }

    [Fact]
    public async Task The_trader_reads_what_the_desk_would_lose_in_each_move_of_the_market()
    {
        var stress = Substitute.For<IDeskStressGrain>();
        grainFactory.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk, Arg.Any<string?>()).Returns(stress);
        stress.MeasureAsync().Returns(new DeskStressView(
            DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000),
            [-10, 10],
            [0],
            [new UnderlyingStressView("BTC", [-1_250.5m, 300m], [new DateOnly(2026, 12, 25)], 0)],
            [-1_250.5m, 300m],
            null));

        var message = await HubSignedInAs("trader-1", "alice").DescribeDeskStress();

        message.MeasuredAtUnixMilliseconds.ShouldBe(1_800_000_000_000);
        message.SpotMovesInPercent.ShouldBe([-10, 10]);
        message.VolatilityMovesInPoints.ShouldBe([0]);
        message.DeskProfitAndLoss.ShouldBe([-1_250.5, 300]);
        var bitcoin = message.Underlyings.ShouldHaveSingleItem();
        bitcoin.UnderlyingSymbol.ShouldBe("BTC");
        bitcoin.ProfitAndLoss.ShouldBe([-1_250.5, 300]);
        bitcoin.EstimatedExpiries.ShouldBe(["2026-12-25"]);
        (bitcoin.WorstMove, message.WorstMove).ShouldBe((0, null));
    }

    [Fact]
    public async Task The_trader_reads_the_result_of_the_hedges_only_when_every_one_is_measured()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        var since = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000);
        desk.DescribeHedgeResultAsync(since).Returns(
            [new HedgeResultLine("BTC", 12.5m), new HedgeResultLine("ETH", -2m)],
            [new HedgeResultLine("BTC", 12.5m), new HedgeResultLine("ETH", null)],
            [],
            null);
        var hub = HubSignedInAs("trader-1", "alice");

        var measured = await hub.DescribeHedgeResult(since.ToUnixTimeMilliseconds());
        var partly = await hub.DescribeHedgeResult(since.ToUnixTimeMilliseconds());
        var withoutHedge = await hub.DescribeHedgeResult(since.ToUnixTimeMilliseconds());
        var notKept = await hub.DescribeHedgeResult(since.ToUnixTimeMilliseconds());

        (measured.Result, measured.UnderlyingsNotMeasured).ShouldSatisfyAllConditions(read => read.Result.ShouldBe("10.5"), read => read.UnderlyingsNotMeasured.ShouldBeEmpty());
        (partly.Result, partly.UnderlyingsNotMeasured).ShouldSatisfyAllConditions(read => read.Result.ShouldBeNull(), read => read.UnderlyingsNotMeasured.ShouldBe(["ETH"]));
        measured.Underlyings.ShouldBe([new HedgeResultOfUnderlyingMessage("BTC", "12.5"), new HedgeResultOfUnderlyingMessage("ETH", "-2")]);
        partly.Underlyings.ShouldBe([new HedgeResultOfUnderlyingMessage("BTC", "12.5"), new HedgeResultOfUnderlyingMessage("ETH", null)]);
        withoutHedge.Underlyings.ShouldNotBeNull().ShouldBeEmpty();
        notKept.Underlyings.ShouldBeNull();
        withoutHedge.Result.ShouldBe("0");
        (notKept.Result, notKept.UnderlyingsNotMeasured).ShouldSatisfyAllConditions(read => read.Result.ShouldBeNull(), read => read.UnderlyingsNotMeasured.ShouldBeEmpty());
    }

    [Fact]
    public async Task The_trader_reads_the_value_at_risk_and_the_underlyings_it_leaves_out()
    {
        var stress = Substitute.For<IDeskStressGrain>();
        grainFactory.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk, Arg.Any<string?>()).Returns(stress);
        var measuredAt = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000);
        var losses = new HistoricalLosses(999, new DateOnly(2024, 4, 3), new DateOnly(2026, 12, 26), 1_000.5m, 2_000.25m, 3_000m, [new DayOfLossLine(new DateOnly(2026, 12, 4), -4_000.75m)]);
        stress.MeasureValueAtRiskAsync().Returns(
            new ValueAtRiskView(measuredAt, losses, ["BTC", "ETH"], ["SOL"], ["ETH"], new ReplayedCrises(["BTC"], [new CrisisLine("CrashOfMay2021", new DateOnly(2021, 5, 15), new DateOnly(2021, 5, 22), -9_000.5m)])),
            new ValueAtRiskView(measuredAt, null, [], ["SOL"], []));

        var message = await HubSignedInAs("trader-1", "alice").DescribeValueAtRisk();

        message.MeasuredAtUnixMilliseconds.ShouldBe(1_800_000_000_000);
        (message.CoveredUnderlyings, message.UnderlyingsWithoutHistory, message.EstimatedUnderlyings).ShouldSatisfyAllConditions(
            named => named.CoveredUnderlyings.ShouldBe(["BTC", "ETH"]),
            named => named.UnderlyingsWithoutHistory.ShouldBe(["SOL"]),
            named => named.EstimatedUnderlyings.ShouldBe(["ETH"]));
        var read = message.Losses.ShouldNotBeNull();
        (read.Days, read.FirstDay, read.LastDay).ShouldBe((999, "2024-04-03", "2026-12-26"));
        (read.At95Percent, read.At99Percent, read.ExpectedShortfall).ShouldBe((1_000.5, 2_000.25, 3_000));
        read.WorstDays.ShouldBe([new DayOfLossMessage("2026-12-04", -4_000.75)]);
        var crises = message.Crises.ShouldNotBeNull();
        crises.Underlyings.ShouldBe(["BTC"]);
        crises.Lines.ShouldBe([new CrisisMessage("CrashOfMay2021", "2021-05-15", "2021-05-22", -9_000.5)]);
        var withoutHistory = await HubSignedInAs("trader-1", "alice").DescribeValueAtRisk();
        withoutHistory.Losses.ShouldBeNull();
        withoutHistory.Crises.ShouldBeNull();
    }

    [Fact]
    public async Task The_trader_reads_what_a_hedge_would_cost_at_once_and_over_a_duration()
    {
        var costs = Substitute.For<IHedgeCostGrain>();
        grainFactory.GetGrain<IHedgeCostGrain>("BTC", Arg.Any<string?>()).Returns(costs);
        costs.EstimateAsync("Sell", 1.5m, TimeSpan.FromMinutes(30)).Returns(new HedgeCostView(120.25m, null));
        var hub = HubSignedInAs("trader-1", "alice");

        (await hub.EstimateHedgeCost(" btc", "Sell", "1.5", 30)).ShouldBe(new HedgeCostMessage(120.25, null));

        costs.EstimateAsync("Buy", 1m, TimeSpan.FromMinutes(1)).Returns(new HedgeCostView(1m, 1m));
        costs.EstimateAsync("Buy", 1m, TimeSpan.FromDays(1)).Returns(new HedgeCostView(2m, 2m));
        (await hub.EstimateHedgeCost("BTC", "Buy", "1", 1)).ShouldBe(new HedgeCostMessage(1, 1));
        (await hub.EstimateHedgeCost("BTC", "Buy", "1", 1_440)).ShouldBe(new HedgeCostMessage(2, 2));

        (await Should.ThrowAsync<HubException>(() => hub.EstimateHedgeCost("BTC", "Sell", "much", 30))).Message.ShouldContain("between 1 and 1440 minutes");
        await Should.ThrowAsync<HubException>(() => hub.EstimateHedgeCost("BTC", "Sell", "1.5", 0));
        await Should.ThrowAsync<HubException>(() => hub.EstimateHedgeCost("BTC", "Sell", "1.5", 1_441));
    }

    [Fact]
    public async Task The_trader_reads_the_risk_a_request_would_leave_on_each_side_and_nothing_once_it_is_settled()
    {
        var request = Substitute.For<IQuoteStreamGrain>();
        var requestId = Guid.NewGuid();
        grainFactory.GetGrain<IQuoteStreamGrain>(requestId, Arg.Any<string?>()).Returns(request);
        var before = new BookRiskLine(1_000.5m, -20m);
        request.DescribeTradeRiskAsync().Returns(
            new TradeRiskView(new RiskAfterTrade(before, new BookRiskLine(2_000m, -40.25m), true, "StressLossTooLarge"), new RiskAfterTrade(before, new BookRiskLine(500m, 0m), false, null)),
            (TradeRiskView?)null);
        var hub = HubSignedInAs("trader-1", "alice");

        var risk = (await hub.DescribeTradeRisk(requestId)).ShouldNotBeNull();

        risk.IfClientBuys.ShouldBe(new RiskAfterTradeMessage(new BookRiskMessage(1_000.5, -20), new BookRiskMessage(2_000, -40.25), true, "StressLossTooLarge"));
        risk.IfClientSells.ShouldBe(new RiskAfterTradeMessage(new BookRiskMessage(1_000.5, -20), new BookRiskMessage(500, 0), false, null));
        (await hub.DescribeTradeRisk(requestId)).ShouldBeNull();
    }

    [Fact]
    public async Task The_trader_is_proposed_the_hedges_that_reduce_the_worst_loss_of_an_underlying()
    {
        var stress = Substitute.For<IDeskStressGrain>();
        grainFactory.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk, Arg.Any<string?>()).Returns(stress);
        var option = new HedgingOptionLine(Guid.NewGuid(), new DateOnly(2026, 12, 25), 72_000m, "Call");
        stress.ProposeHedgesAsync("BTC").Returns(new StressHedgesView(
            "BTC",
            DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000),
            90_000.5m,
            new StressHedgeLine(null, 0m, -1.5m, 80_000m, 0m),
            new StressHedgeLine(null, 0m, 2.25m, 70_000m, 0m),
            [new StressHedgeLine(option, 12m, 0.5m, 20_000m, 600.25m)]));

        var message = (await HubSignedInAs("trader-1", "alice").ProposeStressHedges(" btc ")).ShouldNotBeNull();

        (message.UnderlyingSymbol, message.MeasuredAtUnixMilliseconds, message.WorstLoss).ShouldBe(("BTC", 1_800_000_000_000, 90_000.5));
        message.DeltaOnly.ShouldBe(new StressHedgeMessage(null, 0, -1.5, 80_000, 0));
        message.UnderlyingOnly.ShouldBe(new StressHedgeMessage(null, 0, 2.25, 70_000, 0));
        message.WithAnOption.ShouldBe([new StressHedgeMessage(new HedgingOptionMessage(option.OptionId.ToString(), "2026-12-25", 72_000, "Call"), 12, 0.5, 20_000, 600.25)]);
        (await HubSignedInAs("trader-1", "alice").ProposeStressHedges("ETH")).ShouldBeNull();
    }

    [Fact]
    public async Task A_client_starts_a_parent_order_now_for_its_duration_in_its_own_name_and_may_only_stop_it()
    {
        var order = Substitute.For<IClientParentOrderGrain>();
        grainFactory.GetGrain<IClientParentOrderGrain>(Arg.Any<Guid>(), Arg.Any<string?>()).Returns(order);
        ParentOrderTerms? sent = null;
        order.StartAsync(Arg.Do<ParentOrderTerms>(terms => sent = terms)).Returns(call => ParentOrderViewOf(call.Arg<ParentOrderTerms>(), "Working", ["Pause", "Stop"]));
        var optionId = Guid.NewGuid();

        var message = await HubSignedInAs("client-1", "acme", "Acme Fund").StartParentOrder(optionId, " btc ", "2026-12-25", "60000", "Call", "Buy", "25", "0.1", 120, "3600.5");

        sent.ShouldBe(new ParentOrderTerms("client-1", optionId, "BTC", new DateOnly(2026, 12, 25), 60_000m, "Call", "Buy", 25m, 0.1m, clock.GetUtcNow(), clock.GetUtcNow().AddMinutes(120), 3_600.5m, "Acme Fund"));
        (message.ClientId, message.UnderlyingSymbol, message.ExpiryDate, message.Quantity, message.LimitPrice, message.State).ShouldBe(("client-1", "BTC", "2026-12-25", "25", "3600.5", "Working"));
        (message.StartsAtUnixMilliseconds, message.EndsAtUnixMilliseconds).ShouldBe((1_800_000_000_000, 1_800_007_200_000));
        message.Actions.ShouldBe(["Stop"]);
    }

    [Theory]
    [InlineData("2026/12/25", "Call", "Buy", 60)]
    [InlineData("2026-12-25", "Straddle", "Buy", 60)]
    [InlineData("2026-12-25", "Call", "Hold", 60)]
    [InlineData("2026-12-25", "Call", "Buy", 0)]
    [InlineData("2026-12-25", "Call", "Buy", ClientQuoteRequestHub.LongestParentOrderInMinutes + 1)]
    public async Task A_parent_order_needs_a_readable_expiry_right_side_and_a_duration_of_a_minute_to_a_week(string expiryDate, string right, string side, int durationInMinutes)
    {
        await Should.ThrowAsync<HubException>(() =>
            HubSignedInAs("client-1").StartParentOrder(Guid.NewGuid(), "BTC", expiryDate, "60000", right, side, "1", "1", durationInMinutes, null));

        grainFactory.DidNotReceive().GetGrain<IClientParentOrderGrain>(Arg.Any<Guid>(), Arg.Any<string?>());
    }

    [Theory]
    [InlineData("Call", "Sell", 1)]
    [InlineData("Put", "Buy", ClientQuoteRequestHub.LongestParentOrderInMinutes)]
    public async Task A_parent_order_buys_or_sells_a_call_or_a_put_from_a_minute_to_a_week(string right, string side, int durationInMinutes)
    {
        var order = Substitute.For<IClientParentOrderGrain>();
        grainFactory.GetGrain<IClientParentOrderGrain>(Arg.Any<Guid>(), Arg.Any<string?>()).Returns(order);
        order.StartAsync(Arg.Any<ParentOrderTerms>()).Returns(call => ParentOrderViewOf(call.Arg<ParentOrderTerms>(), "Working", []));

        var message = await HubSignedInAs("client-1").StartParentOrder(Guid.NewGuid(), "BTC", "2026-12-25", "60000", right, side, "1", "1", durationInMinutes, null);

        (message.Right, message.Side, message.EndsAtUnixMilliseconds - message.StartsAtUnixMilliseconds).ShouldBe((right, side, durationInMinutes * 60_000L));
    }

    [Fact]
    public async Task A_client_reads_only_its_own_parent_orders_and_the_trader_reads_every_one_with_its_actions()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        var own = Guid.NewGuid();
        var other = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        desk.DescribeParentOrdersAsync().Returns([new FollowedParentOrder(own, "client-1"), new FollowedParentOrder(other, "client-2"), new FollowedParentOrder(unknown, "client-1")]);
        var ownView = ParentOrderViewOf(TermsOf("client-1"), "Working", ["Pause", "Stop"]) with
        {
            OrderId = own,
            QuantityDone = 5m,
            AveragePrice = 3_601.25m,
            Trades = [new ParentOrderTradeLine(RequestId, 5m, 3_601.25m, DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_060_000))],
        };
        foreach (var (orderId, view) in new[]
        {
            (own, ownView),
            (other, ParentOrderViewOf(TermsOf("client-2"), "Paused", ["Resume", "Stop"]) with { OrderId = other }),
            (unknown, new ParentOrderView(unknown, null, "Working", 0m, null, null, [], null)),
        })
        {
            var order = Substitute.For<IClientParentOrderGrain>();
            order.DescribeAsync().Returns(view);
            grainFactory.GetGrain<IClientParentOrderGrain>(orderId, Arg.Any<string?>()).Returns(order);
        }

        var clientOrders = await HubSignedInAs("client-1").DescribeParentOrders();
        var deskOrders = await HubSignedInAs("trader-1", "alice").DescribeDeskParentOrders();

        var mine = clientOrders.ShouldHaveSingleItem();
        (mine.OrderId, mine.QuantityDone, mine.AveragePrice).ShouldBe((own.ToString(), "5", "3601.25"));
        mine.Trades.ShouldBe([new ParentOrderTradeMessage(RequestId.ToString(), "5", "3601.25", 1_800_000_060_000)]);
        mine.Actions.ShouldBe(["Stop"]);
        deskOrders.Select(order => (order.OrderId, order.ClientId)).ShouldBe([(own.ToString(), "client-1"), (other.ToString(), "client-2")]);
        deskOrders[1].Actions.ShouldBe(["Resume", "Stop"]);
    }

    [Fact]
    public async Task A_client_stops_its_own_parent_order_and_never_the_one_of_another()
    {
        var orderId = Guid.NewGuid();
        var order = Substitute.For<IClientParentOrderGrain>();
        grainFactory.GetGrain<IClientParentOrderGrain>(orderId, Arg.Any<string?>()).Returns(order);
        order.DescribeAsync().Returns(ParentOrderViewOf(TermsOf("client-1"), "Working", ["Pause", "Stop"]));
        order.StopAsync("acme").Returns(ParentOrderViewOf(TermsOf("client-1"), "Stopped", []));

        var stopped = await HubSignedInAs("client-1", "acme").StopOwnParentOrder(orderId);
        await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-2", "other").StopOwnParentOrder(orderId));
        order.DescribeAsync().Returns(new ParentOrderView(orderId, null, "Working", 0m, null, null, [], null));
        await Should.ThrowAsync<HubException>(() => HubSignedInAs("client-1", "acme").StopOwnParentOrder(orderId));

        (stopped.State, stopped.Actions.Length).ShouldBe(("Stopped", 0));
        await order.Received(1).StopAsync(Arg.Any<string>());
    }

    [Fact]
    public async Task The_trader_pauses_resumes_and_stops_a_parent_order_in_their_name()
    {
        var orderId = Guid.NewGuid();
        var order = Substitute.For<IClientParentOrderGrain>();
        grainFactory.GetGrain<IClientParentOrderGrain>(orderId, Arg.Any<string?>()).Returns(order);
        order.PauseAsync("alice").Returns(ParentOrderViewOf(TermsOf("client-1"), "Paused", ["Resume", "Stop"]));
        order.ResumeAsync("alice").Returns(ParentOrderViewOf(TermsOf("client-1"), "Working", ["Pause", "Stop"]));
        order.StopAsync("alice").Returns(ParentOrderViewOf(TermsOf("client-1"), "Stopped", []));
        var hub = HubSignedInAs("trader-1", "alice");

        (await hub.PauseParentOrder(orderId)).Actions.ShouldBe(["Resume", "Stop"]);
        (await hub.ResumeParentOrder(orderId)).State.ShouldBe("Working");
        (await hub.StopParentOrder(orderId)).State.ShouldBe("Stopped");
    }

    private ParentOrderTerms TermsOf(string clientId) =>
        new(clientId, Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, "Call", "Buy", 25m, 1m, clock.GetUtcNow(), clock.GetUtcNow().AddHours(2), null, "Acme Fund");

    private static ParentOrderView ParentOrderViewOf(ParentOrderTerms terms, string state, string[] actions) =>
        new(Guid.NewGuid(), terms, state, 0m, null, null, [], null, actions);

    private static HedgeOrderView HedgeOrderViewOf(HedgeOrderTerms terms, string state, string[] actions) =>
        new(Guid.NewGuid(), terms, state, 0m, null, null, null, [], null, Actions: actions);
}

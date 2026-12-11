using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Quoting.Entities.Tests;

public abstract record LifecycleStep;

public sealed record RepriceStep(double TheoreticalValue) : LifecycleStep;

public sealed record AdjustPricingStep(int HalfSpreadInTicks, int SkewInTicks) : LifecycleStep;

public sealed record PriceManuallyStep(decimal? Bid, decimal? Ask) : LifecycleStep;

public sealed record PullStep : LifecycleStep;

public sealed record ResumeStep : LifecycleStep;

public sealed record RejectStep : LifecycleStep;

public sealed record CancelStep : LifecycleStep;

public sealed record HitStep(bool OnTheVersionSeen, ClientSide Side, int SeenPriceOffsetInTicks) : LifecycleStep;

public sealed record WaitStep(int Seconds) : LifecycleStep;

public static class LifecycleArbitraries
{
    public static Arbitrary<LifecycleStep[]> Lifecycles()
    {
        var reprice = Gen.Choose(0, 8_000).Select(value => (LifecycleStep)new RepriceStep(value / 1.3));
        var adjust = Gen.Choose(1, 4).SelectMany(_ => Gen.Choose(-3, 3), (halfSpread, skew) => (LifecycleStep)new AdjustPricingStep(halfSpread, skew));
        var manual = Gen.Choose(1, 600).SelectMany(_ => Gen.Choose(1, 20), (bidTicks, spreadTicks) =>
            (LifecycleStep)new PriceManuallyStep(bidTicks * QuoteStreamLifecycleProperties.TickSize, (bidTicks + spreadTicks) * QuoteStreamLifecycleProperties.TickSize));
        var oneSidedManual = Gen.Choose(1, 600).Select(askTicks => (LifecycleStep)new PriceManuallyStep(null, askTicks * QuoteStreamLifecycleProperties.TickSize));
        var hit = Gen.Elements(true, false).SelectMany(_ => Gen.Elements(ClientSide.Buy, ClientSide.Sell), (onSeen, side) => (onSeen, side))
            .SelectMany(_ => Gen.Choose(-2, 2), (choice, offset) => (LifecycleStep)new HitStep(choice.onSeen, choice.side, offset));
        var wait = Gen.Choose(0, 40).Select(seconds => (LifecycleStep)new WaitStep(seconds));
        var step = Gen.Frequency(
            (6, reprice),
            (2, adjust),
            (2, manual),
            (1, oneSidedManual),
            (2, Gen.Constant((LifecycleStep)new PullStep())),
            (2, Gen.Constant((LifecycleStep)new ResumeStep())),
            (1, Gen.Constant((LifecycleStep)new RejectStep())),
            (1, Gen.Constant((LifecycleStep)new CancelStep())),
            (5, hit),
            (3, wait));
        return Gen.Choose(1, 40).SelectMany(length => step.ArrayOf(length)).ToArbitrary();
    }
}

public sealed class QuoteStreamLifecycleProperties
{
    public const decimal TickSize = 5m;

    private static readonly DateTimeOffset Opened = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, QuotedRight.Call);

    [Property(Arbitrary = [typeof(LifecycleArbitraries)], MaxTest = 500)]
    public void Every_sequence_of_desk_and_client_actions_keeps_the_request_consistent(LifecycleStep[] steps)
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", ChristmasCall, 1m, Opened, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        var now = Opened;
        var highestVersion = 0L;
        foreach (var step in steps)
        {
            var wasOpen = stream.IsOpen;
            var statusBefore = stream.Status;
            var quoteBefore = stream.CurrentQuote;
            var decisionsBefore = stream.Decisions.Count;
            Acceptance? acceptance = null;
            switch (step)
            {
                case RepriceStep reprice:
                    stream.Reprice(new OptionPricingInputs(reprice.TheoreticalValue, TickSize, ScreenMarket.None), now);
                    break;
                case AdjustPricingStep adjust:
                    stream.AdjustAutomaticPricing(new AutomaticPricing(adjust.HalfSpreadInTicks, adjust.SkewInTicks), now);
                    break;
                case PriceManuallyStep manual:
                    PriceManuallyUnlessRefused(stream, manual, now);
                    break;
                case PullStep:
                    stream.Pull(now);
                    break;
                case ResumeStep:
                    stream.Resume(now);
                    break;
                case RejectStep:
                    stream.Reject("size too large", now);
                    break;
                case CancelStep:
                    stream.Cancel(now);
                    break;
                case HitStep hit:
                    var seenVersion = quoteBefore?.Version ?? 0;
                    var seenPrice = quoteBefore?.PriceFor(hit.Side) is { } shown ? shown + (hit.SeenPriceOffsetInTicks * TickSize) : (decimal?)null;
                    acceptance = stream.Accept(hit.OnTheVersionSeen ? seenVersion : seenVersion - 1, hit.Side, seenPrice, Guid.NewGuid(), now);
                    if (acceptance.Value.Trade is { } trade)
                    {
                        statusBefore.ShouldBe(QuoteStreamStatus.Streaming);
                        quoteBefore.ShouldNotBeNull();
                        now.ShouldBeLessThanOrEqualTo(quoteBefore.Value.ValidUntil);
                        trade.Price.ShouldBe(quoteBefore.Value.PriceFor(hit.Side)!.Value);
                        if (!hit.OnTheVersionSeen && seenPrice is { } seen)
                        {
                            (hit.Side == ClientSide.Buy ? trade.Price <= seen : trade.Price >= seen).ShouldBeTrue("a replaced quote is only served when no worse for the client");
                        }
                    }

                    break;
                case WaitStep wait:
                    now = now.AddSeconds(wait.Seconds);
                    stream.ExpireIfOver(now);
                    break;
            }

            if (!wasOpen)
            {
                stream.Status.ShouldBe(statusBefore, "a settled request never changes");
                stream.CurrentQuote.ShouldBeNull();
                acceptance?.Trade.ShouldBeNull();
            }

            if (statusBefore == QuoteStreamStatus.Pulled)
            {
                acceptance?.Trade.ShouldBeNull("a pulled price cannot be hit");
            }

            if (stream.CurrentQuote is { } quote)
            {
                stream.Status.ShouldBe(QuoteStreamStatus.Streaming);
                quote.Version.ShouldBeGreaterThanOrEqualTo(highestVersion);
                if (quote.Version != quoteBefore?.Version)
                {
                    quote.Version.ShouldBeGreaterThan(highestVersion, "a new quote never reuses a version");
                }

                highestVersion = Math.Max(highestVersion, quote.Version);
                if (quote is { Bid: { } bid, Ask: { } ask })
                {
                    bid.ShouldBeLessThan(ask);
                }

                (quote.Bid is null or > 0m).ShouldBeTrue();
                (quote.Ask is null or > 0m).ShouldBeTrue();
                (quote.Bid % TickSize ?? 0m).ShouldBe(0m);
                (quote.Ask % TickSize ?? 0m).ShouldBe(0m);
            }

            (stream.Trade is not null).ShouldBe(stream.Status == QuoteStreamStatus.Accepted);
            stream.Decisions.Count.ShouldBeGreaterThanOrEqualTo(decisionsBefore);
            if (now >= stream.ExpiresAt && step is WaitStep && wasOpen)
            {
                stream.Status.ShouldBe(QuoteStreamStatus.Expired);
            }
        }
    }

    private static void PriceManuallyUnlessRefused(QuoteStream stream, PriceManuallyStep manual, DateTimeOffset now)
    {
        var mode = stream.Mode;
        try
        {
            stream.PriceManually(manual.Bid, manual.Ask, now);
        }
        catch (ArgumentException)
        {
            stream.Mode.ShouldBe(mode);
        }
    }
}

using System.Globalization;
using Gateway.QuoteRequests;
using Quoting.Contracts;

namespace Gateway.Tests;

public sealed class ParentOrderMessageTests
{
    private static readonly Guid Order = Guid.Parse("0199a000-0000-7000-8000-000000000001");
    private static readonly Guid Option = Guid.Parse("0199a000-0000-7000-8000-000000000002");
    private static readonly Guid Child = Guid.Parse("0199a000-0000-7000-8000-000000000003");
    private static readonly DateTimeOffset Start = DateTimeOffset.FromUnixTimeMilliseconds(1_798_000_000_000);

    private static ParentOrderView Working() => new(
        Order,
        new ParentOrderTerms("sub-carol", Option, "DOGE", new DateOnly(2027, 1, 29), 0.175m, "Call", "Buy", 1_000.5m, 0.1m, Start, Start.AddMinutes(30), 0.0125m, "carol"),
        "Working",
        250.25m,
        0.0121m,
        Child,
        [new ParentOrderTradeLine(Child, 250.25m, 0.0121m, Start.AddMinutes(1))],
        null,
        ["Pause", "Stop"]);

    [Fact]
    public void The_desk_reads_the_whole_order_with_what_it_may_do()
    {
        var shown = ParentOrderMessage.ForDesk(Working());

        shown.ShouldBeEquivalentTo(new ParentOrderMessage(
            Order.ToString(), "sub-carol", "carol", Option.ToString(), "DOGE", "2027-01-29", "0.175", "Call", "Buy", "1000.5",
            1_798_000_000_000, 1_798_001_800_000, "0.0125", "Working", "250.25", "0.0121", Child.ToString(),
            [new ParentOrderTradeMessage(Child.ToString(), "250.25", "0.0121", 1_798_000_060_000)], null, ["Pause", "Stop"]));
    }

    [Fact]
    public void The_client_reads_the_same_order_and_may_only_stop_it()
    {
        var shown = ParentOrderMessage.ForClient(Working());

        shown.Actions.ShouldBe(["Stop"]);
        ParentOrderMessage.ForClient(Working() with { Actions = null }).Actions.ShouldBeEmpty();
        (shown with { Actions = ["Pause", "Stop"] }).ShouldBeEquivalentTo(ParentOrderMessage.ForDesk(Working()));
    }

    [Fact]
    public void An_order_refused_before_it_was_kept_shows_its_refusal_and_empty_terms()
    {
        var shown = ParentOrderMessage.ForDesk(new ParentOrderView(Order, null, "Refused", 0, null, null, [], "UnknownOption"));

        shown.ShouldBeEquivalentTo(new ParentOrderMessage(
            Order.ToString(), "", null, "", "", "", "0", "", "", "0", 0, 0, null, "Refused", "0", null, null, [], "UnknownOption", []));
    }

    [Fact]
    public void Amounts_cross_the_wire_the_same_way_whatever_the_language_of_the_server()
    {
        var language = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(string.Empty) { NumberFormat = { NumberDecimalSeparator = "," } };
            0.5m.ToString(CultureInfo.CurrentCulture).ShouldBe("0,5");

            ParentOrderMessage.ForDesk(Working()).LimitPrice.ShouldBe("0.0125");
        }
        finally
        {
            CultureInfo.CurrentCulture = language;
        }
    }
}

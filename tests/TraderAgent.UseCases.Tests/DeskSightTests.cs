using TraderAgent.Entities;

namespace TraderAgent.UseCases.Tests;

public sealed class DeskSightTests
{
    private const string January = "BTC:2027-01-29";

    private static readonly DeskEvent Edge = new(DeskEventKind.EdgeBeyondTheThreshold, January, "The best edge on January.");
    private static readonly DeskEvent Crossed = new(DeskEventKind.VenuesCrossed, January, "Two venues cross on January.");
    private static readonly DeskEvent Silent = new(DeskEventKind.VenueWentSilent, "BTC:Deribit", "Deribit is silent.");

    [Fact]
    public void An_opportunity_is_new_on_a_chain_the_trader_already_followed() =>
        new DeskSight([Edge, Crossed, Silent], [January]).NewSince(new DeskSight([], [January])).ShouldBe([Silent, Crossed, Edge]);

    [Fact]
    public void What_a_chain_already_offers_when_the_trader_starts_to_follow_it_is_only_learned()
    {
        var now = new DeskSight([Edge, Crossed, Silent], [January]);

        now.NewSince(new DeskSight([], ["BTC:2027-03-26"])).ShouldBe([Silent]);
        now.NewSince(new DeskSight([])).ShouldBe([Silent]);
    }

    [Fact]
    public void An_opportunity_that_still_holds_is_not_new() =>
        new DeskSight([Edge with { Told = "Another strike." }], [January]).NewSince(new DeskSight([Edge], [January])).ShouldBeEmpty();
}

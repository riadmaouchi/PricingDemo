namespace Quoting.Entities.Tests;

public sealed class TraderPresenceTests
{
    private static readonly DateTimeOffset Activated = new(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);
    private static readonly AbsenceWatch Watch = new(TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(30));

    [Fact]
    public void The_desk_counts_its_activation_as_a_presence_so_it_never_halts_before_a_full_timeout()
    {
        var presence = new TraderPresence(Activated);

        Watch.IsDue(presence.LastPresence, Activated.AddSeconds(119)).ShouldBeFalse();
        Watch.Warns(presence.LastPresence, Activated.AddSeconds(89)).ShouldBeFalse();
        Watch.Warns(presence.LastPresence, Activated.AddSeconds(90)).ShouldBeTrue();
        Watch.IsDue(presence.LastPresence, Activated.AddMinutes(2)).ShouldBeTrue();
        Watch.HaltAt(presence.LastPresence).ShouldBe(Activated.AddMinutes(2));
    }

    [Fact]
    public void Any_trader_reporting_postpones_the_halt_and_an_older_report_never_brings_it_closer()
    {
        var presence = new TraderPresence(Activated);

        presence.Report("alice", Activated.AddMinutes(1));
        presence.Report("bob", Activated.AddSeconds(30));
        presence.Report(" ", Activated.AddMinutes(5));

        presence.LastPresence.ShouldBe(Activated.AddMinutes(1));
        presence.LastSeen.Keys.ShouldBe(["alice", "bob"], ignoreOrder: true);
        Watch.IsDue(presence.LastPresence, Activated.AddMinutes(2)).ShouldBeFalse();
        Watch.IsDue(presence.LastPresence, Activated.AddMinutes(3)).ShouldBeTrue();
    }

    [Fact]
    public void A_trader_is_present_for_a_minute_after_the_last_report()
    {
        var presence = new TraderPresence(Activated);
        presence.Report("bob", Activated);
        presence.Report("alice", Activated.AddSeconds(30));

        presence.PresentAt(Activated.AddMinutes(1)).ShouldBe(["alice", "bob"]);
        presence.PresentAt(Activated.AddSeconds(61)).ShouldBe(["alice"]);
        presence.PresentAt(Activated.AddMinutes(2)).ShouldBeEmpty();
    }

    [Fact]
    public void A_timeout_of_zero_turns_the_watch_off()
    {
        var off = Watch with { Timeout = TimeSpan.Zero };

        off.IsOn.ShouldBeFalse();
        off.HaltAt(Activated).ShouldBeNull();
        off.IsDue(Activated, Activated.AddDays(1)).ShouldBeFalse();
        off.Warns(Activated, Activated.AddDays(1)).ShouldBeFalse();
    }
}

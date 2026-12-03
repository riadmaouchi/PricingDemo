using MarketData.Entities;

namespace MarketData.Tests.FeedSharing;

public sealed class HedgedForwardingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 14, 30, 0, TimeSpan.Zero);
    private static readonly TimeSpan CoverDelay = TimeSpan.FromMilliseconds(50);

    private static string ChainOf(int responsibleMember) =>
        Enumerable.Range(0, 100).Select(index => $"UND{index}:2026-12-19").First(chain => EdgePartitions.ResponsibleMemberOf(chain) == responsibleMember);

    private static ForwardedChain Chain(string chainKey, int milliseconds) => new("deribit", chainKey, Now.AddMilliseconds(milliseconds));

    [Fact]
    public void Every_chain_has_exactly_one_responsible_member_and_both_members_get_some()
    {
        var members = Enumerable.Range(0, 1_000).Select(index => EdgePartitions.ResponsibleMemberOf($"UND{index}:2026-12-19")).ToArray();

        members.ShouldAllBe(member => member == 0 || member == 1);
        members.Count(member => member == 0).ShouldBeInRange(400, 600);
    }

    [Fact]
    public void The_responsible_member_forwards_a_copy_at_once_and_drops_the_second_copy_of_the_same_round()
    {
        var chain = ChainOf(responsibleMember: 0);
        var responsible = new HedgedForwarding<string>(memberOfPair: 0, CoverDelay);

        responsible.Receive(Chain(chain, 120), "copy from feeder A", Now).ShouldBe(CopyDecision.ForwardNow);
        responsible.Receive(Chain(chain, 120), "copy from feeder B", Now).ShouldBe(CopyDecision.Drop);
        responsible.Receive(Chain(chain, 100), "late older copy", Now).ShouldBe(CopyDecision.Drop);
        responsible.Receive(Chain(chain, 130), "next round", Now).ShouldBe(CopyDecision.ForwardNow);
    }

    [Fact]
    public void The_partner_covers_a_copy_and_lets_it_go_when_the_responsible_member_forwarded_it()
    {
        var chain = ChainOf(responsibleMember: 0);
        var partner = new HedgedForwarding<string>(memberOfPair: 1, CoverDelay);

        partner.Receive(Chain(chain, 120), "copy", Now).ShouldBe(CopyDecision.CoverLater);
        partner.SawForwarded(Chain(chain, 120));

        partner.DueForCover(Now + CoverDelay).ShouldBeEmpty();
        partner.Covering.ShouldBe(0);
    }

    [Fact]
    public void The_partner_forwards_the_copy_itself_when_nothing_as_recent_passed_within_the_cover_delay()
    {
        var chain = ChainOf(responsibleMember: 0);
        var partner = new HedgedForwarding<string>(memberOfPair: 1, CoverDelay);
        partner.Receive(Chain(chain, 120), "copy", Now);
        partner.SawForwarded(Chain(chain, 110));

        partner.DueForCover(Now + CoverDelay - TimeSpan.FromMilliseconds(1)).ShouldBeEmpty();
        partner.DueForCover(Now + CoverDelay).ShouldBe(["copy"]);
        partner.DueForCover(Now + CoverDelay * 3).ShouldBeEmpty();
        partner.Receive(Chain(chain, 120), "second copy", Now + CoverDelay).ShouldBe(CopyDecision.Drop);
    }

    [Fact]
    public void A_copy_reaching_the_partner_after_its_round_crossed_the_link_is_dropped_at_once()
    {
        var chain = ChainOf(responsibleMember: 0);
        var partner = new HedgedForwarding<string>(memberOfPair: 1, CoverDelay);
        partner.SawForwarded(Chain(chain, 120));

        partner.Receive(Chain(chain, 120), "late copy", Now).ShouldBe(CopyDecision.Drop);
        partner.Covering.ShouldBe(0);
    }

    [Fact]
    public void The_partner_covers_only_the_newest_copy_of_a_chain()
    {
        var chain = ChainOf(responsibleMember: 0);
        var partner = new HedgedForwarding<string>(memberOfPair: 1, CoverDelay);

        partner.Receive(Chain(chain, 120), "older", Now).ShouldBe(CopyDecision.CoverLater);
        partner.Receive(Chain(chain, 120), "same round from the other feeder", Now).ShouldBe(CopyDecision.Drop);
        partner.Receive(Chain(chain, 140), "newer", Now).ShouldBe(CopyDecision.CoverLater);

        partner.DueForCover(Now + CoverDelay).ShouldBe(["newer"]);
    }

    [Fact]
    public void A_restarted_member_starts_empty_and_lets_at_most_one_duplicate_through()
    {
        var chain = ChainOf(responsibleMember: 0);
        var before = new HedgedForwarding<string>(memberOfPair: 0, CoverDelay);
        before.Receive(Chain(chain, 120), "copy", Now);

        var restarted = new HedgedForwarding<string>(memberOfPair: 0, CoverDelay);

        restarted.Receive(Chain(chain, 120), "copy again", Now).ShouldBe(CopyDecision.ForwardNow);
        restarted.Receive(Chain(chain, 120), "copy again", Now).ShouldBe(CopyDecision.Drop);
    }

    [Fact]
    public void Each_partition_has_one_live_pair_and_a_lost_pair_moves_only_its_own_partitions()
    {
        FeederPair[] four = [new(0), new(1), new(2), new(3)];
        var owners = Enumerable.Range(0, 64).ToDictionary(partition => partition, partition => EdgePartitions.OwnerOf(partition, four));
        var withoutPairTwo = Enumerable.Range(0, 64).ToDictionary(partition => partition, partition => EdgePartitions.OwnerOf(partition, [new(0), new(1), new(3)]));

        owners.Values.Distinct().Count().ShouldBe(4);
        owners.Values.GroupBy(owner => owner).ShouldAllBe(partitions => partitions.Count() >= 8);
        owners.Where(owner => owner.Value != new FeederPair(2)).ShouldAllBe(owner => withoutPairTwo[owner.Key] == owner.Value);
        withoutPairTwo.Values.ShouldNotContain(new FeederPair(2));
        EdgePartitions.PartitionsOf(new FeederPair(1), four, 64).Count.ShouldBe(owners.Values.Count(owner => owner == new FeederPair(1)));
        EdgePartitions.OwnerOf(5, []).ShouldBeNull();
        EdgePartitions.OwnerOf(5, four).ShouldBe(new FeederPair(2));
        EdgePartitions.OwnerOf(17, four).ShouldBe(new FeederPair(1));
    }
}

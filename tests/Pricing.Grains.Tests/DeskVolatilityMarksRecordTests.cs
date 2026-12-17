using Pricing.Contracts;

namespace Pricing.Grains.Tests;

public sealed class DeskVolatilityMarksRecordTests
{
    private static readonly DateOnly Today = new(2026, 12, 17);

    private static List<DeskVolatilityMarksRevision> RevisionsOf(DateOnly expiryDate) =>
        [new DeskVolatilityMarksRevision(1, 2, 0, "alice", new DateTimeOffset(expiryDate.AddDays(-3), TimeOnly.MinValue, TimeSpan.Zero), null)];

    [Fact]
    public void Marks_of_expiries_before_today_are_forgotten_and_the_others_kept()
    {
        var record = new DeskVolatilityMarksRecord
        {
            RevisionsByExpiry =
            {
                [Today.AddDays(-1)] = RevisionsOf(Today.AddDays(-1)),
                [Today] = RevisionsOf(Today),
                [Today.AddDays(8)] = RevisionsOf(Today.AddDays(8)),
            },
        };

        record.ForgetExpiriesBefore(Today).ShouldBeTrue();

        record.RevisionsByExpiry.Keys.Order().ShouldBe([Today, Today.AddDays(8)]);
    }

    [Fact]
    public void Nothing_to_forget_says_so()
    {
        var record = new DeskVolatilityMarksRecord { RevisionsByExpiry = { [Today] = RevisionsOf(Today) } };

        record.ForgetExpiriesBefore(Today).ShouldBeFalse();

        record.RevisionsByExpiry.Count.ShouldBe(1);
    }
}

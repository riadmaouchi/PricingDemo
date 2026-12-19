using Pricing.Contracts;

namespace Pricing.Grains.Tests;

public sealed class OptionColumnsSelectionTests
{
    private static OptionTheoreticalValueColumns ColumnsOf(Guid[] ids, bool withDeskValues)
    {
        double[] Column(int offset) => [.. ids.Select((_, index) => (double)(offset + index))];
        return new(
            ids, [.. ids.Select((_, index) => index % 2 == 0 ? OptionRightCode.Call : OptionRightCode.Put)], Column(100), Column(200), Column(300), Column(400), Column(500), Column(600), Column(700),
            Column(800), Column(900), Column(1_000), Column(1_100), Column(1_200), Column(1_300), Column(1_400), Column(1_500), Column(1_600), Column(1_700),
            [.. ids.Select((_, index) => index)], [.. ids.Select((_, index) => index + 10)],
            withDeskValues ? Column(1_800) : null, withDeskValues ? Column(1_900) : null);
    }

    [Fact]
    public void A_request_receives_only_the_lines_of_its_legs_whole_and_in_the_order_asked()
    {
        Guid[] ids = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var columns = ColumnsOf(ids, withDeskValues: true);

        var legs = columns.Only([ids[3], ids[1], Guid.NewGuid(), ids[3]]);

        legs.OptionIds.ShouldBe([ids[3], ids[1]]);
        legs.LineAt(0).ShouldBe(columns.LineAt(3));
        legs.LineAt(1).ShouldBe(columns.LineAt(1));
    }

    [Fact]
    public void Columns_without_desk_values_stay_without_them_and_no_leg_gives_no_line()
    {
        Guid[] ids = [Guid.NewGuid(), Guid.NewGuid()];
        var columns = ColumnsOf(ids, withDeskValues: false);

        var legs = columns.Only([ids[0]]);

        (legs.DeskFairValues, legs.DeskVolatilities).ShouldBe((null, null));
        legs.LineAt(0).ShouldBe(columns.LineAt(0));
        columns.Only([]).OptionCount.ShouldBe(0);
    }
}

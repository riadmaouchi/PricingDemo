namespace Quoting.Entities.Tests;

public sealed class SlicingScheduleTests
{
    [Fact]
    public void A_volume_profile_reads_the_same_hours_of_the_five_days_before_and_never_what_follows_the_start()
    {
        var start = new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

        VolumeProfile.SamePeriodOfTheDaysBefore(start, start.AddHours(2)).ShouldBe(
            [.. Enumerable.Range(1, 5).Select(day => (start.AddDays(-day), start.AddDays(-day).AddHours(2)))]);
        VolumeProfile.SamePeriodOfTheDaysBefore(start, start.AddDays(1))[0].ShouldBe((start.AddDays(-1), start));
        VolumeProfile.SamePeriodOfTheDaysBefore(start, start.AddDays(1).AddTicks(1))[0].Before.ShouldBe(start.AddDays(-1).AddTicks(1));
    }

    [Fact]
    public void A_volume_profile_adds_the_days_part_by_part_and_needs_a_volume()
    {
        VolumeProfile.Summing([[3m, 1m], [1m, 0m]])!.Weights.ShouldBe([4m, 1m]);
        VolumeProfile.Summing([]).ShouldBeNull();
        VolumeProfile.Summing([[], []]).ShouldBeNull();
        VolumeProfile.Summing([[0m, 0m], [0m, 0m]]).ShouldBeNull();
        VolumeProfile.Summing([[1m, 1m], [1m]]).ShouldBeNull();
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(1_440, 288)]
    [InlineData(2_880, 288)]
    public void A_volume_profile_is_cut_in_parts_of_five_minutes_and_at_most_a_day_of_them(int minutes, int buckets) =>
        VolumeProfile.BucketsOf(TimeSpan.FromMinutes(minutes)).ShouldBe(buckets);

    private static readonly DateTimeOffset Start = new(2026, 12, 22, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(1);

    private static SlicingSchedule Twap(decimal? limit = null) =>
        new(SlicingStrategy.Twap, HedgeSide.Buy, 50m, Start, End, limit, 0m, null);

    [Fact]
    public void A_twap_works_its_quantity_in_equal_parts_of_its_duration_and_is_done_at_its_end()
    {
        var twap = Twap();

        twap.TargetDoneAt(Start).ShouldBe(0m);
        twap.TargetDoneAt(Start.AddMinutes(15)).ShouldBe(12.5m);
        twap.TargetDoneAt(Start.AddMinutes(30)).ShouldBe(25m);
        twap.TargetDoneAt(End).ShouldBe(50m);
        twap.TargetDoneAt(End.AddMinutes(5)).ShouldBe(50m);
        twap.TargetDoneAt(Start.AddMinutes(-5)).ShouldBe(0m);
    }

    [Fact]
    public void A_slice_catches_up_to_the_target_and_never_sends_more_than_what_remains()
    {
        var twap = Twap();

        twap.NextSliceUnits(Start.AddMinutes(30), filled: 20m, marketPrice: 60_000m, venueVolumeSinceLastSlice: 0m).ShouldBe(5m);
        twap.NextSliceUnits(Start.AddMinutes(30), filled: 25m, marketPrice: 60_000m, venueVolumeSinceLastSlice: 0m).ShouldBe(0m);
        twap.NextSliceUnits(Start.AddMinutes(30), filled: 30m, marketPrice: 60_000m, venueVolumeSinceLastSlice: 0m).ShouldBe(0m);
        twap.NextSliceUnits(End, filled: 49m, marketPrice: 60_000m, venueVolumeSinceLastSlice: 0m).ShouldBe(1m);
        twap.NextSliceUnits(End, filled: 50m, marketPrice: 60_000m, venueVolumeSinceLastSlice: 0m).ShouldBe(0m);
    }

    [Fact]
    public void Nothing_is_sent_before_the_start_after_the_deadline_or_beyond_the_limit_price()
    {
        var limited = Twap(limit: 60_000m);
        var sold = limited with { Side = HedgeSide.Sell };

        limited.NextSliceUnits(Start.AddMinutes(-1), 0m, 59_000m, 0m).ShouldBe(0m);
        limited.NextSliceUnits(End.AddSeconds(1), 0m, 59_000m, 0m).ShouldBe(0m);
        limited.NextSliceUnits(Start.AddMinutes(30), 0m, 60_000.01m, 0m).ShouldBe(0m);
        limited.NextSliceUnits(Start.AddMinutes(30), 0m, 60_000m, 0m).ShouldBe(25m);
        sold.NextSliceUnits(Start.AddMinutes(30), 0m, 59_999.99m, 0m).ShouldBe(0m);
        sold.NextSliceUnits(Start.AddMinutes(30), 0m, 60_000m, 0m).ShouldBe(25m);
    }

    [Fact]
    public void A_vwap_follows_the_volume_profile_of_its_period_and_falls_back_to_time_without_one()
    {
        var profile = new VolumeProfile([3m, 1m]);
        var vwap = Twap() with { Strategy = SlicingStrategy.Vwap, Profile = profile };

        vwap.TargetDoneAt(Start.AddMinutes(15)).ShouldBe(18.75m);
        vwap.TargetDoneAt(Start.AddMinutes(30)).ShouldBe(37.5m);
        vwap.TargetDoneAt(Start.AddMinutes(45)).ShouldBe(43.75m);
        (vwap with { Profile = null }).TargetDoneAt(Start.AddMinutes(30)).ShouldBe(25m);
        (vwap with { Profile = new VolumeProfile([0m, 0m]) }).TargetDoneAt(Start.AddMinutes(30)).ShouldBe(25m);
        (vwap with { Profile = new VolumeProfile([-1m, 2m]) }).TargetDoneAt(Start.AddMinutes(30)).ShouldBe(25m);
    }

    [Fact]
    public void A_volume_profile_reads_the_share_done_at_any_point_of_its_period_and_keeps_empty_buckets()
    {
        var profile = new VolumeProfile([0m, 2m]);
        var vwap = Twap() with { Strategy = SlicingStrategy.Vwap, Profile = profile };

        profile.ShareDoneAt(-0.5m).ShouldBe(0m);
        profile.ShareDoneAt(0.5m).ShouldBe(0m);
        profile.ShareDoneAt(0.75m).ShouldBe(0.5m);
        profile.ShareDoneAt(1m).ShouldBe(1m);
        profile.ShareDoneAt(1.5m).ShouldBe(1m);
        vwap.TargetDoneAt(Start.AddMinutes(30)).ShouldBe(0m);
        vwap.TargetDoneAt(Start.AddMinutes(45)).ShouldBe(25m);
    }

    [Fact]
    public void A_percentage_of_volume_takes_its_share_of_what_the_venue_traded_since_the_last_slice()
    {
        var pov = Twap() with { Strategy = SlicingStrategy.Pov, ParticipationRate = 0.1m };

        pov.NextSliceUnits(Start.AddMinutes(10), filled: 0m, marketPrice: 60_000m, venueVolumeSinceLastSlice: 120m).ShouldBe(12m);
        pov.NextSliceUnits(Start.AddMinutes(10), filled: 45m, marketPrice: 60_000m, venueVolumeSinceLastSlice: 120m).ShouldBe(5m);
        pov.NextSliceUnits(Start.AddMinutes(10), filled: 0m, marketPrice: 60_000m, venueVolumeSinceLastSlice: -3m).ShouldBe(0m);
    }

    [Fact]
    public void The_average_fill_is_compared_with_the_time_and_volume_weighted_prices_of_the_period()
    {
        var samples = new[]
        {
            new MarketSample(Start, 100m, 1m),
            new MarketSample(Start.AddMinutes(30), 110m, 3m),
        };

        ExecutionBenchmark.TimeWeightedPrice(samples).ShouldBe(105m);
        ExecutionBenchmark.VolumeWeightedPrice(samples).ShouldBe(107.5m);
        ExecutionBenchmark.TimeWeightedPrice([]).ShouldBeNull();
        ExecutionBenchmark.VolumeWeightedPrice([new MarketSample(Start, 100m, 0m)]).ShouldBeNull();
        ExecutionBenchmark.SlippageInBasisPoints(HedgeSide.Buy, 101m, 100m).ShouldBe(100m);
        ExecutionBenchmark.SlippageInBasisPoints(HedgeSide.Sell, 101m, 100m).ShouldBe(-100m);
    }
}

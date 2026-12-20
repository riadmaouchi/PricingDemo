namespace Pricing.Entities.Tests;

public sealed class SpotHistoryTests
{
    private static readonly DateTimeOffset Midnight = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Keeps_the_first_price_of_each_quarter_of_an_hour()
    {
        var history = new SpotHistory([]);

        history.Record(100, Midnight.AddMinutes(1)).ShouldBeTrue();
        history.Record(101, Midnight.AddMinutes(14)).ShouldBeFalse();
        history.Record(102, Midnight.AddMinutes(15)).ShouldBeTrue();

        history.SamplesAt(Midnight.AddMinutes(20)).ShouldBe([new SpotSample(Midnight, 100), new SpotSample(Midnight.AddMinutes(15), 102)]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Never_records_a_price_that_is_not_one(double price)
    {
        var history = new SpotHistory([]);

        history.Record(price, Midnight).ShouldBeFalse();

        history.SamplesAt(Midnight).ShouldBeEmpty();
    }

    [Fact]
    public void Shows_the_last_day_only_and_forgets_older_samples_once_a_new_one_comes()
    {
        var history = new SpotHistory([new SpotSample(Midnight.AddDays(-2), 90), new SpotSample(Midnight.AddDays(-1), 95)]);
        var now = Midnight.AddMinutes(5);

        history.SamplesAt(now).ShouldBe([]);
        history.SamplesAt(Midnight).ShouldBe([new SpotSample(Midnight.AddDays(-1), 95)]);

        history.Record(100, now).ShouldBeTrue();

        history.SamplesAt(now).ShouldBe([new SpotSample(Midnight, 100)]);
        history.PriceADayBefore(now).ShouldBe(95);
    }

    [Fact]
    public void Forgetting_alone_is_a_change_worth_keeping()
    {
        var history = new SpotHistory([new SpotSample(Midnight.AddDays(-2), 90), new SpotSample(Midnight, 100)]);

        history.Record(101, Midnight.AddMinutes(3)).ShouldBeTrue();
        history.Record(102, Midnight.AddMinutes(4)).ShouldBeFalse();
    }

    [Fact]
    public void The_price_a_day_before_is_the_sample_of_the_same_quarter_of_an_hour_yesterday()
    {
        var history = new SpotHistory([new SpotSample(Midnight.AddDays(-1).AddMinutes(30), 95), new SpotSample(Midnight.AddDays(-1).AddMinutes(45), 96)]);

        history.PriceADayBefore(Midnight.AddMinutes(44)).ShouldBe(95);
        history.PriceADayBefore(Midnight.AddMinutes(45)).ShouldBe(96);
        history.PriceADayBefore(Midnight.AddHours(1)).ShouldBeNull();
    }

    [Fact]
    public void Samples_are_placed_on_their_quarter_of_an_hour_in_universal_time()
    {
        var paris = new DateTimeOffset(2026, 12, 20, 1, 7, 0, TimeSpan.FromHours(1));

        SpotHistory.SampleTimeOf(paris).ShouldBe(Midnight);
        new SpotHistory([new SpotSample(paris, 100), new SpotSample(Midnight.AddMinutes(3), 101)]).SamplesAt(Midnight.AddMinutes(10)).ShouldBe([new SpotSample(Midnight, 100)]);
    }
}

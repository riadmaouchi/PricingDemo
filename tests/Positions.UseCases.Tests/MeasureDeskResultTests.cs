using System.Collections.ObjectModel;
using Positions.Entities;

namespace Positions.UseCases.Tests;

public sealed class MeasureDeskResultTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Evening = Morning.AddHours(18);
    private static readonly DateOnly January = new(2027, 1, 29);

    private sealed class RecordedPrices : IRecordedOptionPrices
    {
        public Dictionary<(OptionChainOfTheDesk Chain, DateTimeOffset At), Dictionary<OptionTerms, decimal>> Known { get; } = [];

        public List<(OptionChainOfTheDesk Chain, DateTimeOffset At)> Asked { get; } = [];

        public Task<IReadOnlyDictionary<OptionTerms, decimal>> PricesAtAsync(OptionChainOfTheDesk chain, DateTimeOffset at, CancellationToken cancellationToken)
        {
            Asked.Add((chain, at));
            return Task.FromResult<IReadOnlyDictionary<OptionTerms, decimal>>(Known.TryGetValue((chain, at), out var prices) ? prices : ReadOnlyDictionary<OptionTerms, decimal>.Empty);
        }
    }

    private static PositionedOption OptionOf(string underlying, DateOnly expiry, decimal strike = 90_000m, OptionRight right = OptionRight.Call) =>
        new(Guid.NewGuid(), underlying, expiry, strike, right);

    [Fact]
    public async Task Each_option_is_priced_with_its_own_strike_and_right_at_both_ends_of_the_period()
    {
        var chain = new OptionChainOfTheDesk("BTC", January);
        var prices = new RecordedPrices
        {
            Known =
            {
                [(chain, Morning)] = new() { [new(90_000m, OptionRight.Call)] = 100m, [new(90_000m, OptionRight.Put)] = 50m, [new(95_000m, OptionRight.Call)] = 7m },
                [(chain, Evening)] = new() { [new(90_000m, OptionRight.Call)] = 110m, [new(90_000m, OptionRight.Put)] = 45m, [new(95_000m, OptionRight.Call)] = 1_000m },
            },
        };
        var book = new PositionBookForTests
        {
            Movements =
            [
                new(OptionOf("BTC", January), 1m, 1m, 0m),
                new(OptionOf("BTC", January, right: OptionRight.Put), -2m, -2m, 0m),
            ],
        };

        var results = await new MeasureDeskResult(book, prices).MeasureAsync(Morning, Evening, TestContext.Current.CancellationToken);

        results.ShouldBe([new UnderlyingResult("BTC", 20m, 2, 0)]);
        book.PeriodsRead.ShouldBe([(Morning, Evening)]);
        prices.Asked.ShouldBe([(chain, Morning), (chain, Evening)]);
    }

    [Fact]
    public async Task Prices_are_asked_only_where_the_desk_held_something()
    {
        var february = January.AddMonths(1);
        var book = new PositionBookForTests
        {
            Movements =
            [
                new(OptionOf("BTC", January), 1m, 0m, -100m),
                new(OptionOf("BTC", february), 0m, 1m, 100m),
                new(OptionOf("ETH", January), 0m, 0m, -5m),
            ],
        };
        var prices = new RecordedPrices();

        var results = await new MeasureDeskResult(book, prices).MeasureAsync(Morning, Evening, TestContext.Current.CancellationToken);

        prices.Asked.ShouldBe([(new OptionChainOfTheDesk("BTC", January), Morning), (new OptionChainOfTheDesk("BTC", february), Evening)]);
        results.ShouldBe([new UnderlyingResult("BTC", null, 0, 2), new UnderlyingResult("ETH", 5m, 1, 0)]);
    }

    [Fact]
    public async Task Every_chain_is_read_however_many_the_desk_holds()
    {
        var expiries = Enumerable.Range(0, 9).Select(week => January.AddDays(7 * week)).ToArray();
        var prices = new RecordedPrices();
        foreach (var expiry in expiries)
        {
            prices.Known[(new("BTC", expiry), Morning)] = new() { [new(90_000m, OptionRight.Call)] = 100m };
            prices.Known[(new("BTC", expiry), Evening)] = new() { [new(90_000m, OptionRight.Call)] = 101m };
        }

        var book = new PositionBookForTests { Movements = [.. expiries.Select(expiry => new OptionMovement(OptionOf("BTC", expiry), 1m, 1m, 0m))] };

        (await new MeasureDeskResult(book, prices).MeasureAsync(Morning, Evening, TestContext.Current.CancellationToken))
            .ShouldBe([new UnderlyingResult("BTC", 9m, 9, 0)]);
        prices.Asked.Count.ShouldBe(18);
    }
}

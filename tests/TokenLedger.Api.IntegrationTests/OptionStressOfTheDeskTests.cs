using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Pricing.Contracts;
using TokenLedger.Adapters.Settlement;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class OptionStressOfTheDeskTests
{
    private static readonly Expiry January = new("BTC", new DateOnly(2027, 1, 29));

    private readonly Guid optionId = Guid.NewGuid();
    private readonly IOptionChainGrain chain = Substitute.For<IOptionChainGrain>();
    private readonly FakeTimeProvider time = new();
    private readonly OptionStressOfTheDesk stress;

    public OptionStressOfTheDeskTests()
    {
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IOptionChainGrain>("BTC|2027-01-29").Returns(chain);
        chain.ValueUnderStressAsync(Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<IReadOnlyList<MarketMoveLine>>()).Returns(call =>
            [new StressedTheoreticalValue(optionId, 100, [.. call.Arg<IReadOnlyList<MarketMoveLine>>().Select(move => 100 + move.SpotMoveInPercent + (move.VolatilityMoveInPoints / 100))])]);
        stress = new OptionStressOfTheDesk(grains, time, NullLogger<OptionStressOfTheDesk>.Instance);
    }

    private static OptionChainTheoreticalValuesUpdate Update(bool isSpotStale = false, bool isExpired = false, string volatilitySource = "Smile") =>
        new("BTC", January.Date, 1, default, 62_000, default, 1, isSpotStale, isExpired, null!, 0.5, 62_000, volatilitySource);

    private void Sends(params OptionChainTheoreticalValuesUpdate[] updates) =>
        chain.WatchOptionsAsync(Arg.Any<Guid[]>(), Arg.Any<CancellationToken>()).Returns(updates.ToAsyncEnumerable());

    private Task<IReadOnlyDictionary<Guid, StressedOption>> ValueAsync() => stress.ValueAsync(January, [optionId], TestContext.Current.CancellationToken);

    [Fact]
    public async Task The_options_are_valued_after_every_move_of_the_margin()
    {
        Sends(Update());

        var valued = (await ValueAsync()).ShouldHaveSingleItem();

        valued.Key.ShouldBe(optionId);
        valued.Value.Value.ShouldBe(100);
        valued.Value.ValuesAfterEachMove.ShouldBe(MarginMoves.All.Select(move => 100 + move.SpotInPercent + (move.VolatilityInPoints / 100)));
        valued.Value.IsMeasured.ShouldBeTrue();
    }

    [Fact]
    public async Task A_dead_an_expired_or_a_closed_market_values_nothing()
    {
        Sends(Update(isSpotStale: true), Update(isExpired: true), Update(volatilitySource: "Parameters"));

        (await ValueAsync()).ShouldBeEmpty();

        await chain.DidNotReceiveWithAnyArgs().ValueUnderStressAsync(default!, default!);
    }

    [Fact]
    public async Task A_chain_without_a_smile_is_valued_at_the_calibrated_volatility_after_a_second()
    {
        chain.WatchOptionsAsync(Arg.Any<Guid[]>(), Arg.Any<CancellationToken>()).Returns(WithoutASmile());

        (await ValueAsync()).ShouldHaveSingleItem();

        async IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WithoutASmile()
        {
            yield return Update(volatilitySource: "Parameters");
            chain.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IOptionChainGrain.ValueUnderStressAsync)).ShouldBe(0);
            time.Advance(OptionStressOfTheDesk.SmileWait);
            await Task.CompletedTask;
            yield return Update(volatilitySource: "Parameters");
        }
    }

    [Fact]
    public async Task A_chain_that_says_nothing_is_not_waited_for()
    {
        chain.WatchOptionsAsync(Arg.Any<Guid[]>(), Arg.Any<CancellationToken>()).Returns(call => Silent(call.Arg<CancellationToken>()));

        var reading = ValueAsync();
        time.Advance(OptionStressOfTheDesk.ReadingTimeout);

        (await reading).ShouldBeEmpty();

        static async IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> Silent([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await new TaskCompletionSource().Task.WaitAsync(cancellationToken);
            yield break;
        }
    }
}

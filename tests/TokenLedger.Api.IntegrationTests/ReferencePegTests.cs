using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Pricing.Contracts;
using TokenLedger.Adapters.Settlement;
using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class ReferencePegTests
{
    private readonly IStablecoinPegsGrain pegs = Substitute.For<IStablecoinPegsGrain>();
    private readonly FakeTimeProvider time = new();
    private readonly ReferencePegOfTheDesk referencePeg;

    public ReferencePegTests()
    {
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IStablecoinPegsGrain>(IStablecoinPegsGrain.Key).Returns(pegs);
        referencePeg = new ReferencePegOfTheDesk(grains, time, NullLogger<ReferencePegOfTheDesk>.Instance);
    }

    private static StablecoinPegReading Reading(string token, string status) => new(token, "USD", 1, 0, null, status);

    private Task<PegStatus> ReadAsync() => referencePeg.ReadAsync(TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("Lost", PegStatus.Lost)]
    [InlineData("Held", PegStatus.Held)]
    [InlineData("Strained", PegStatus.Strained)]
    [InlineData("SomethingNew", PegStatus.Unknown)]
    public async Task The_peg_of_the_reference_stablecoin_alone_is_read(string status, PegStatus expected)
    {
        pegs.DescribePegsAsync().Returns([Reading("USDT", "Lost"), Reading("USDC", status)]);

        (await ReadAsync()).ShouldBe(expected);
    }

    [Fact]
    public async Task A_peg_that_is_not_followed_or_cannot_be_read_is_unknown()
    {
        pegs.DescribePegsAsync().Returns([Reading("USDT", "Lost")]);
        (await ReadAsync()).ShouldBe(PegStatus.Unknown);

        pegs.DescribePegsAsync().ThrowsAsync(new TimeoutException());
        (await ReadAsync()).ShouldBe(PegStatus.Unknown);
    }

    [Fact]
    public async Task A_pricing_engine_that_does_not_answer_is_not_waited_for()
    {
        pegs.DescribePegsAsync().Returns(new TaskCompletionSource<StablecoinPegReading[]>().Task);

        var reading = ReadAsync();
        time.Advance(ReferencePegOfTheDesk.ReadingTimeout);

        (await reading).ShouldBe(PegStatus.Unknown);
    }
}

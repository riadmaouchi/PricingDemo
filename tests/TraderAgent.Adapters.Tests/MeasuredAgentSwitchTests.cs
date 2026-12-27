using NSubstitute;
using TraderAgent.Adapters.Actions;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Tests;

public sealed class MeasuredAgentSwitchTests : IDisposable
{
    private readonly IAgentSwitch kept = Substitute.For<IAgentSwitch>();
    private readonly CountedMeasurements measurements = new();
    private readonly MeasuredAgentSwitch agentSwitch;

    public MeasuredAgentSwitchTests() => agentSwitch = new MeasuredAgentSwitch(kept, measurements.Metrics);

    public void Dispose() => measurements.Dispose();

    [Theory]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 0)]
    [InlineData(true, false, 0)]
    [InlineData(false, false, 0)]
    public async Task Only_a_trader_stopping_the_actions_counts(bool wasOff, bool isOff, int counted)
    {
        kept.IsOffAsync("ada").Returns(wasOff);
        measurements.Observed("desk.agent.switched-off").ShouldBe(0);

        await agentSwitch.SwitchAsync("ada", isOff);

        await kept.Received(1).SwitchAsync("ada", isOff);
        measurements.Observed("desk.agent.switched-off").ShouldBe(counted);
    }

    [Fact]
    public async Task A_stop_that_could_not_be_kept_is_not_counted()
    {
        kept.SwitchAsync("ada", true).Returns(Task.FromException(new TimeoutException()));

        await Should.ThrowAsync<TimeoutException>(() => agentSwitch.SwitchAsync("ada", isOff: true));

        measurements.Observed("desk.agent.switched-off").ShouldBe(0);
    }

    [Fact]
    public async Task The_switch_is_read_as_it_is_kept()
    {
        kept.IsOffAsync("ada").Returns(true);

        (await agentSwitch.IsOffAsync("ada")).ShouldBeTrue();
        (await agentSwitch.IsOffAsync("grace")).ShouldBeFalse();
    }
}

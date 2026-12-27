using TraderAgent.Adapters.Model;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Actions;

public sealed class MeasuredAgentSwitch(IAgentSwitch agentSwitch, TraderAgentMetrics metrics) : IAgentSwitch
{
    public Task<bool> IsOffAsync(string trader) => agentSwitch.IsOffAsync(trader);

    public async Task SwitchAsync(string trader, bool isOff)
    {
        var wasOff = await agentSwitch.IsOffAsync(trader);
        await agentSwitch.SwitchAsync(trader, isOff);
        if (isOff && !wasOff)
        {
            metrics.CountSwitchedOff();
        }
    }
}

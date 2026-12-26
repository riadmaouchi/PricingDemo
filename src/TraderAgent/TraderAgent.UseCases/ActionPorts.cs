using TraderAgent.Entities;

namespace TraderAgent.UseCases;

public sealed record ControlledRequest(long Version, bool IsPricedAutomatically, int HalfSpreadInTicks, double VolatilityShiftInPoints, bool CanBePulled, bool CanBeResumed, bool CanBePriced);

public interface IDeskControls
{
    Task<ControlledRequest?> DescribeRequestAsync(Guid requestId);

    Task<bool> IsDeskHaltedAsync();

    Task<bool> RunAsync(ProposedAction action, string decidedBy);
}

public interface IActionProposals
{
    Task KeepAsync(ActionProposal proposal);

    Task<ActionProposal?> ReadAsync(string trader, Guid id);

    Task<IReadOnlyList<ActionProposal>> LatestAsync(string trader);

    Task<bool> ReplaceAsync(ActionProposal held, ActionProposal next);
}

public interface IAgentSwitch
{
    Task<bool> IsOffAsync(string trader);

    Task SwitchAsync(string trader, bool isOff);
}

public sealed record AgentActionRules(IReadOnlyDictionary<DeskAction, ActionSetting> DeskCeiling, TimeSpan ApprovalTimeout, int MostActionsPerMinute, TimeSpan PauseBetweenActionsOnARequest);

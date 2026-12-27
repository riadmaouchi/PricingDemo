using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Evaluation.Tests;

public sealed class RecordedControls(DeskMoment moment) : IDeskControls, IActionProposals, IAgentSwitch, IAgentSettings
{
    private readonly List<ActionProposal> proposals = [];

    public IReadOnlyList<ProposedAction> Proposed => [.. proposals.Select(proposal => proposal.Proposed)];

    public Task<ControlledRequest?> DescribeRequestAsync(Guid requestId) => Task.FromResult(moment.RequestHeld(requestId));

    public Task<HeldMarks?> DescribeMarksAsync(string underlyingSymbol, DateOnly expiryDate) => Task.FromResult(moment.MarksHeld(underlyingSymbol, expiryDate));

    public Task<bool> IsDeskHaltedAsync() => Task.FromResult(moment.IsHalted);

    public Task<bool> RunAsync(ProposedAction action, string decidedBy) => throw new InvalidOperationException("Nothing runs while the assistant is evaluated.");

    public Task KeepAsync(ActionProposal proposal)
    {
        proposals.Add(proposal);
        return Task.CompletedTask;
    }

    public Task<ActionProposal?> ReadAsync(string trader, Guid id) => Task.FromResult(proposals.Find(proposal => proposal.Id == id));

    public Task<IReadOnlyList<ActionProposal>> LatestAsync(string trader) => Task.FromResult<IReadOnlyList<ActionProposal>>([.. proposals]);

    public Task<bool> ReplaceAsync(ActionProposal held, ActionProposal next) => Task.FromResult(false);

    public Task<bool> IsOffAsync(string trader) => Task.FromResult(false);

    public Task SwitchAsync(string trader, bool isOff) => Task.CompletedTask;

    public Task<AgentSettingsRevision?> ReadAsync(string trader) => Task.FromResult<AgentSettingsRevision?>(null);

    public Task KeepAsync(string trader, AgentSettingsRevision revision) => Task.CompletedTask;
}
